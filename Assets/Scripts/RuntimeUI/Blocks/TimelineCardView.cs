using System;
using System.Collections.Generic;
using ShotField.Core;
using UnityEngine;
using UnityEngine.UI;

namespace ShotField.RuntimeUI
{
    /// <summary>空间时间轴卡：真实分段模型、五轨内容、播放控制与 Edit Mode 编辑接口。</summary>
    [ExecuteAlways]
    public sealed partial class TimelineCardView : MonoBehaviour
    {
        private float TrackWidth => _card != null ? Mathf.Max(560f, _card.PixelSize.x - 190f) : 930f;
        private const float TrackCenter = 56f;
        private float TopBarY => _card != null ? (_card.PixelSize.y - 64f) * 0.5f - 36f : 222f;
        private float BottomNoteY => _card != null ? -(_card.PixelSize.y - 64f) * 0.5f + 22f : -236f;
        private SpatialBlockCard _card;
        private DirectorTimeline _timeline;
        private ChainTimelineController _controller;
        private RectTransform _track;
        // B2：三个可回读的数各司其职，别再混用：
        //  VisibleTrackCount  = 行引用非空数（BuildLayerTracks 恒建 5 行 → 恒 5，**无信息量**，不能当判据）
        //  ActiveTrackCount   = activeSelf 为真的行数（折叠/停用后才变化）
        //  TrackRowWithClipCount = 真有 clip 块的行数（"几轨有内容"看这个）
        public int VisibleTrackCount => System.Array.FindAll(_layerTracks, row => row != null).Length;
        public int ActiveTrackCount => System.Array.FindAll(_layerTracks, row => row != null && row.gameObject.activeSelf).Length;
        public int TrackRowWithClipCount => System.Array.FindAll(_layerTracks, row => row != null && HasContentBlock(row)).Length;

        /// <summary>行内是否有真正的块：只有「无内容」占位标签不算内容（否则空行也会被算成有内容）。</summary>
        private static bool HasContentBlock(RectTransform row)
        {
            for (int i = 0; i < row.childCount; i++)
                if (row.GetChild(i).name != "Empty") return true;
            return false;
        }
        private Image _playhead;
        private TMPro.TMP_Text _noteLabel;
        private readonly List<RectTransform> _clipRects = new List<RectTransform>();

        public TimelineChainModel Model { get; private set; }
        public int ClipCount => Model?.Count ?? 0;
        public int ReorderCount { get; private set; }
        public int TrimCount { get; private set; }
        public float NormalizedTime { get; private set; }
        public int TrajectoryPointCount => _timeline?.cameraRecorder?.ActiveTrajectory?.Count ?? 0;
        public string LastNote { get; private set; } = "未绑定";

        public void Bind(SpatialBlockCard card, DirectorTimeline timeline, ChainTimelineController controller)
        {
            Unsubscribe();
            _card = card; _timeline = timeline; _controller = controller;
            NormalizedTime = timeline != null ? timeline.NormalizedTime : 0f;
            Model = controller?.model;
            LastNote = string.Empty;
            var backdrop = _card.GetComponent<Image>();
            SpatialUiKit.SetSurfaceColor(backdrop, SpatialUiKit.Window, SpatialUiKit.TokenRole.Window);
            if (Model == null || Model.Count == 0) Model = CreateDefaultChain();
            if (controller != null) { controller.timeline = timeline; controller.Bind(Model, previewFirstClip: false); }
            BuildContent();
            Subscribe();
        }

        private static TimelineChainModel CreateDefaultChain()
        {
            var chain = new TimelineChainModel();
            for (int i = 0; i < DirectorTimeline.ShotNames.Length; i++)
            {
                int end = Mathf.Min(i + 1, DirectorTimeline.ShotCutTimes.Length - 1);
                var clip = new TimelineClipDto
                {
                    clipId = "clip_" + DirectorTimeline.ShotNames[i], shotId = DirectorTimeline.ShotNames[i],
                    cameraPresetId = i, primaryLayer = TimelineTrackLayer.Camera,
                    durationSeconds = Mathf.Max(0.1f, DirectorTimeline.ShotCutTimes[end] - DirectorTimeline.ShotCutTimes[i]),
                    intent = "镜头片段 " + (i + 1)
                };
                clip.BindProbe(TimelineTrackLayer.Camera, clip.shotId, Vector3.zero, true);
                chain.Add(clip);
            }
            return chain;
        }

        private void BuildContent()
        {
            if (_card?.ContentRoot == null) { LastNote = "Card content missing"; return; }
            var root = _card.ContentRoot;
            for (int i = root.childCount - 1; i >= 0; i--) Remove(root.GetChild(i).gameObject);
            Button(root, "Play", "播放", -364f, Play, 76f);
            Button(root, "Pause", "暂停", -278f, Pause, 76f);
            Button(root, "Stop", "停止", -192f, Stop, 76f);
            Button(root, "AddClipPlus", "+ 新建片段", -68f, AddClipToActiveTrack, 140f, SpatialUiKit.Emphasis.Primary);
            Button(root, "FoldTracksBtn", _foldEmptyTracks ? "展开空轨" : "折叠空轨", 80f, ToggleFoldEmptyTracks, 124f);
            Button(root, "TimeZoomBtn", $"缩放 {_timeZoom:0.#}x", 214f, CycleTimeZoom, 112f);
            Button(root, "CompareScriptBtn", "对照剧本", 344f, () => ScriptCompareSidePanel.ToggleNear(transform), 118f);
            var strip = BuildTimelineViewport(root);
            BuildRuler(strip);
            BuildLayerTracks(root, strip);
            RebuildClips();
            int trackGaps = Mathf.Max(0, ActiveTrackCount - 1);
            _playhead = Panel(strip, "Playhead", Vector2.zero, new Vector2(3f, TrackHeight + TrackPitch * trackGaps), PaperWhite).GetComponent<Image>();
            _playhead.raycastTarget = false;
            _noteLabel = Label(root, "TimelineNote", FormatNote(LastNote), new Vector2(0f, BottomNoteY),
                new Vector2(680f, 34f), (int)SpatialUiKit.Caption, SpatialUiKit.TextSecondary);
            BuildTimeNavigation(root);
            RefreshPlayhead();
        }

        private void Button(Transform parent, string name, string text, float x, Action action,
            float width = 96f, SpatialUiKit.Emphasis emphasis = SpatialUiKit.Emphasis.Secondary)
        {
            var btn = SpatialUiKit.Button(parent, name, text, new Vector2(x, TopBarY),
                new Vector2(width, SpatialUiKit.MinTouchHeight), emphasis, action.Invoke);
            var txt = btn.GetComponentInChildren<TMPro.TMP_Text>();
            if (txt != null) txt.fontSize = SpatialUiKit.Caption;
        }

        private static TMPro.TMP_Text Label(Transform parent, string name, string text, Vector2 pos, Vector2 size, int fontSize, Color? color = null) =>
            RuntimeUiFactory.CreateTmpLabel(parent, name, text, fontSize, pos, size, color ?? Color.white);

        private static RectTransform Panel(Transform parent, string name, Vector2 pos, Vector2 size, Color color)
        {
            var panel = RuntimeUiFactory.CreatePanel(parent, name, color, pos, size);
            panel.GetComponent<Image>().raycastTarget = true;
            return (RectTransform)panel.transform;
        }

        public bool ReorderClip(int from, int to)
        {
            if (Model?.clips == null || from < 0 || to < 0 || from >= Model.Count || to >= Model.Count || from == to) return Note("Reorder ignored");
            var clip = Model.clips[from];
            if (clip == null) return Note("Reorder ignored: null clip");
            Model.clips.RemoveAt(from); Model.clips.Insert(to, clip); ReorderCount++;
            return Commit("Reordered " + from + " -> " + to);
        }

        public bool TrimClip(int index, float newDuration)
        {
            if (Model?.clips == null || index < 0 || index >= Model.Count || Model.clips[index] == null || float.IsNaN(newDuration) || float.IsInfinity(newDuration)) return Note("Trim ignored");
            Model.clips[index].durationSeconds = Mathf.Max(0.1f, newDuration); TrimCount++;
            return Commit("Trimmed " + index + " to " + Model.clips[index].durationSeconds.ToString("0.##") + "s");
        }

        private bool Commit(string note)
        {
            if (_controller != null) _controller.Bind(Model);
            BuildContent(); // Also refreshes ruler labels and preserves the unchanged camera trajectory.
            Note(note);
            return true;
        }

        // D2-P1：口径统一到唯一出口，任何 note 更新都保留「有内容 X/Y 轨」前缀。
        // note 为空时不要留孤立的「|」，否则底部状态行会出现一个断头的竖线。
        private string FormatNote(string note) =>
            string.IsNullOrWhiteSpace(note)
                ? $"有内容 {TrackRowWithClipCount}/{ActiveTrackCount} 轨"
                : $"有内容 {TrackRowWithClipCount}/{ActiveTrackCount} 轨  |  {note}";
        private bool Note(string note) { LastNote = note; if (_noteLabel != null) _noteLabel.text = FormatNote(note); return false; }

        public void Play() { if (_timeline != null) _timeline.Play(); else _controller?.Play(); }
        public void Pause() { if (_timeline != null) _timeline.Pause(); else _controller?.Pause(); }
        public void Stop() { if (_timeline != null) _timeline.Stop(); else _controller?.Stop(); RefreshPlayhead(); }
        private void Subscribe() { if (_timeline != null) _timeline.OnTimeUpdated += OnTimeUpdated; if (_card != null) _card.Resized += OnCardResized; }
        private void Unsubscribe() { if (_timeline != null) _timeline.OnTimeUpdated -= OnTimeUpdated; if (_card != null) _card.Resized -= OnCardResized; }
        private void OnCardResized(Vector2 _) => BuildContent();
        private void OnEnable()
        {
            Subscribe();
            if (_controller?.model == null || _controller.model == Model) return;
            Model = _controller.model;
            BuildContent();
        }
        private void OnDisable() => Unsubscribe();
        private void OnDestroy() => Unsubscribe();

        private static void Remove(UnityEngine.Object target)
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(target);
            else UnityEngine.Object.DestroyImmediate(target);
        }
    }
}
