using System;
using System.Collections.Generic;
using ShotField.Core;
using UnityEngine;
using UnityEngine.UI;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 1~5 层时间轴架构扩展：机位、演员、道具/载具、音频、灯光分层与空间探针状态绑定。
    /// </summary>
    public sealed partial class TimelineCardView
    {
        public static readonly string[] LayerNames = { "机位", "演员", "道具/载具", "音频", "灯光" };
        public static Color BlockFill => SpatialUiKit.Control;
        public static Color BlockFillSelected => SpatialUiKit.SelectedFill;
        public static Color GoldFrame => SpatialUiKit.Gold;
        public static Color PaperWhite => SpatialUiKit.TextPrimary;
        public static Color EmptyText => SpatialUiKit.TextSecondary;
        public static Color BlockOutline => SpatialUiKit.Hairline;
        public static Color TrackRowBg => SpatialUiKit.Card;

        /// <summary>左缘竖条：机位→灯光中性冷暖渐变，清晰区分五轨。</summary>
        public static readonly Color[] LayerColors =
        {
            new Color32(98, 106, 118, 255),
            new Color32(120, 129, 141, 255),
            new Color32(144, 152, 163, 255),
            new Color32(176, 184, 194, 255),
            new Color32(226, 230, 235, 255)
        };

        private readonly RectTransform[] _layerTracks = new RectTransform[5];
        private readonly RectTransform[] _trackLabels = new RectTransform[5];
        private TimelineTrackLayer _activeLayer = TimelineTrackLayer.Camera;
        private string _selectedClipId;

        public TimelineTrackLayer ActiveLayer => _activeLayer;

        private static string GetLayerName(TimelineTrackLayer layer)
        {
            int idx = (int)layer;
            return idx >= 0 && idx < LayerNames.Length ? LayerNames[idx] : layer.ToString();
        }

        public void SelectTrackLayer(TimelineTrackLayer layer)
        {
            _activeLayer = layer;
            Note($"切换轨道: {GetLayerName(layer)}");
        }

        internal void SelectClip(int index)
        {
            if (Model?.clips == null || index < 0 || index >= Model.Count) return;
            var clip = Model.clips[index];
            if (clip == null) return;
            _activeLayer = clip.primaryLayer;
            _selectedClipId = clip.clipId;
            FindAnyObjectByType<ThreeCardWorkspace>()?.InspectClip(this, clip);
            Note($"已选中{GetLayerName(clip.primaryLayer)}片段");
            BuildContent();
        }

        public bool BindSpatialProbe(int clipIndex, TimelineTrackLayer layer, string targetId, Vector3 worldPos)
        {
            if (Model == null || clipIndex < 0 || clipIndex >= Model.Count) return false;
            var clip = Model.clips[clipIndex];
            if (clip == null) return false;
            clip.BindProbe(layer, targetId, worldPos, true);
            Commit($"探针绑定: {GetLayerName(layer)} -> {targetId}");
            return true;
        }

        public bool TryGetSpatialProbe(int clipIndex, TimelineTrackLayer layer, out SpatialProbeBindingDto probe)
        {
            probe = null;
            if (Model == null || clipIndex < 0 || clipIndex >= Model.Count) return false;
            var clip = Model.clips[clipIndex];
            if (clip == null) return false;
            return clip.TryGetProbe(layer, out probe);
        }

        public void SyncSpatialProbesFromContext(SceneContextDto context)
        {
            if (context == null || Model == null) return;
            for (int i = 0; i < Model.Count; i++)
            {
                var clip = Model.clips[i];
                if (clip == null) continue;
                if (!string.IsNullOrEmpty(clip.actorId))
                {
                    var actorObj = context.objects?.Find(o => o.objectId == clip.actorId || o.displayName == clip.actorId);
                    if (actorObj != null) clip.BindProbe(TimelineTrackLayer.Actor, clip.actorId, actorObj.position.ToUnityVector3(), true);
                }
                var camObj = context.objects?.Find(o => o.objectId == SceneContextCapture.DirectorCameraId);
                if (camObj != null) clip.BindProbe(TimelineTrackLayer.Camera, SceneContextCapture.DirectorCameraId, camObj.position.ToUnityVector3(), true);
            }
        }

        public string GetTrackLayerSummary(TimelineTrackLayer layer)
        {
            int boundCount = 0;
            if (Model?.clips != null)
                for (int i = 0; i < Model.Count; i++)
                    if (Model.clips[i] != null && Model.clips[i].TryGetProbe(layer, out _)) boundCount++;
            return $"{GetLayerName(layer)}轨 (绑定探针: {boundCount}/{ClipCount})";
        }

        private const float TrackHeight = 52f;
        private const float TrackPitch = 60f;
        private const float TrackTop = 100f;
        private bool _foldEmptyTracks;
        private float _timeZoom = 1f;

        private void ToggleFoldEmptyTracks() { _foldEmptyTracks = !_foldEmptyTracks; BuildContent(); Note(_foldEmptyTracks ? "已折叠空轨" : "已展开五轨"); }
        private void CycleTimeZoom()
        {
            _timeZoom = _timeZoom < 1.4f ? 1.5f : (_timeZoom < 1.9f ? 2f : 1f);
            _timeOffset = Mathf.Clamp(NormalizedTime - VisibleTimeFraction * 0.5f, 0f, 1f - VisibleTimeFraction);
            BuildContent();
            Note($"时间尺度 {_timeZoom:0.#}x");
        }

        private void BuildLayerTracks(Transform root, Transform strip)
        {
            float labelX = TrackCenter - TrackWidth * 0.5f - 62f;
            for (int i = 0; i < LayerNames.Length; i++)
            {
                float y = TrackTop - i * TrackPitch;
                _trackLabels[i] = Label(root, "TrackLabel_" + i, LayerNames[i],
                    new Vector2(labelX, y), new Vector2(108f, TrackHeight), (int)SpatialUiKit.Caption,
                    SpatialUiKit.TextPrimary).rectTransform;
                _layerTracks[i] = Panel(strip, "Track_" + i, new Vector2(0f, y),
                    new Vector2(StripWidth, TrackHeight), TrackRowBg);
            }
            _track = _layerTracks[0];
        }

        private void BuildRuler(Transform root)
        {
            float total = Model?.TotalDuration ?? 60f;
            int divisions = _timeZoom > 1f ? 8 : 4;
            for (int i = 0; i <= divisions; i++)
            {
                float progress = i / (float)divisions;
                float x = StripWidth * (progress - 0.5f);
                Panel(root, "Tick", new Vector2(x, 146f), new Vector2(2f, 12f), SpatialUiKit.Hairline);
                float labelX = Mathf.Clamp(x, 30f - StripWidth * 0.5f, StripWidth * 0.5f - 30f);
                Label(root, "Time", (total * progress).ToString("0.#") + "s", new Vector2(labelX, 166f),
                    new Vector2(72f, 32f), (int)SpatialUiKit.Caption, SpatialUiKit.TextSecondary);
            }
            AddRulerInput(root);
        }

        private void RebuildClips()
        {
            _clipRects.Clear();
            if (Model?.clips == null) return;
            float total = Mathf.Max(0.1f, Model.TotalDuration);
            var occupied = new bool[LayerNames.Length];
            for (int i = 0; i < Model.Count; i++)
            {
                var clip = Model.clips[i];
                _clipRects.Add(null);
                if (clip == null) continue;
                int primary = Mathf.Clamp((int)clip.primaryLayer, 0, _layerTracks.Length - 1);
                float duration = Mathf.Max(0.1f, clip.durationSeconds);
                float width = StripWidth * duration / total;
                float x = StripWidth * Model.StartTime(i) / total + (width - StripWidth) * 0.5f;
                var kind = (TimelineTrackLayer)primary;
                occupied[primary] = true;
                _clipRects[i] = BuildClipBlock(clip, i, kind, x, width, clip.clipId == _selectedClipId);
                if (clip.actorTake != null && Application.isPlaying)
                    Debug.Log($"[Timeline] clip={clip.clipId} layer={kind} row={primary} take={clip.actorTake.takeId} frames={clip.actorTake.Count}");
            }
            int nextRow = 0;
            for (int i = 0; i < _layerTracks.Length; i++)
            {
                bool visible = !_foldEmptyTracks || occupied[i];
                var track = _layerTracks[i];
                var label = _trackLabels[i];
                track.gameObject.SetActive(visible);
                label.gameObject.SetActive(visible);
                if (!visible) continue;
                float y = TrackTop - nextRow++ * TrackPitch;
                track.anchoredPosition = new Vector2(0f, y);
                label.anchoredPosition = new Vector2(label.anchoredPosition.x, y);
                if (!occupied[i])
                    Label(label.parent, "Empty_" + i, "无内容",
                        new Vector2(TrackCenter - TrackWidth * 0.5f + 72f, y), new Vector2(128f, TrackHeight),
                        (int)SpatialUiKit.Caption, EmptyText);
            }
        }
    }
}
