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
        // 2026-12-01 美术定版：块填充五轨同一色 #2E3238，取消彩虹。
        // 轨间区分改由「左缘 3px 竖条 + 明度阶梯」承担（相邻档比 1.47 / 1.38 / 1.35 / 1.52）。
        public static readonly Color BlockFill = new Color32(46, 50, 56, 255);          // #2E3238
        public static readonly Color BlockFillSelected = new Color32(25, 27, 31, 255);  // #191B1F
        public static readonly Color GoldFrame = new Color32(201, 169, 97, 255);        // #C9A961
        public static readonly Color PaperWhite = new Color32(242, 239, 233, 255);      // #F2EFE9
        public static readonly Color EmptyText = new Color32(194, 196, 199, 255);       // #C2C4C7（8.68:1）
        public static readonly Color BlockOutline = new Color(0.949f, 0.937f, 0.914f, 0.10f);
        public static readonly Color TrackRowBg = new Color32(58, 62, 69, 255);         // #3A3E45

        /// <summary>左缘竖条：机位→灯光由暗到亮，是五轨唯一的层级区分手段。</summary>
        public static readonly Color[] LayerColors =
        {
            new Color32(110, 115, 122, 255), // 0 机位 #6E737A
            new Color32(138, 143, 150, 255), // 1 演员 #8A8F96
            new Color32(165, 169, 175, 255), // 2 道具/载具 #A5A9AF
            new Color32(194, 196, 199, 255), // 3 音频 #C2C4C7
            new Color32(242, 239, 233, 255)  // 4 灯光 #F2EFE9
        };

        private readonly RectTransform[] _layerTracks = new RectTransform[5];
        private readonly RectTransform[] _trackLabels = new RectTransform[5];
        private TimelineTrackLayer _activeLayer = TimelineTrackLayer.Camera;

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

        private const float TrackHeight = 48f;
        private const float TrackPitch = 54f;
        private const float TrackTop = 78f;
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
            for (int i = 0; i < LayerNames.Length; i++)
            {
                float y = TrackTop - i * TrackPitch;
                _trackLabels[i] = Label(root, "TrackLabel_" + i, LayerNames[i],
                    new Vector2(-315f, y), new Vector2(76f, TrackHeight), 16).rectTransform;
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
                Panel(root, "Tick", new Vector2(x, 118f), new Vector2(2f, 10f), new Color(0.5f, 0.52f, 0.56f));
                float labelX = Mathf.Clamp(x, 30f - StripWidth * 0.5f, StripWidth * 0.5f - 30f);
                Label(root, "Time", (total * progress).ToString("0.#"), new Vector2(labelX, 137f), new Vector2(60f, 34f), 16);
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
                _clipRects[i] = BuildClipBlock(clip, i, kind, x, width, kind == _activeLayer);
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
                        new Vector2(TrackCenter - TrackWidth * 0.5f + 72f, y), new Vector2(128f, TrackHeight), 16, EmptyText);
            }
        }
    }
}
