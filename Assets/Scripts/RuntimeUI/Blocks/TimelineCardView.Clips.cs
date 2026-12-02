using ShotField.Core;
using UnityEngine;
using UnityEngine.UI;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 五轨内容的主控块与标签。
    /// 单独成文件是为了让 TimelineCardView.Tracks.cs 守住 200 行预算；不参与布局与播放。
    /// </summary>
    public sealed partial class TimelineCardView
    {
        public void AddCapturedShot(ShotData shot)
        {
            Model = _controller?.model ?? Model;
            if (shot == null || Model == null || Model.clips.Exists(clip => clip?.shotId == shot.shotId)) return;
            Model.clips.RemoveAll(clip => clip?.primaryLayer == TimelineTrackLayer.Camera &&
                clip.clipId?.StartsWith("clip_SH_", System.StringComparison.Ordinal) == true);
            Model.Add(new TimelineClipDto
            {
                clipId = shot.shotId,
                shotId = shot.shotId,
                primaryLayer = TimelineTrackLayer.Camera,
                durationSeconds = shot.trajectory?.totalDuration > 0f ? shot.trajectory.totalDuration : 5f,
                intent = shot.intent
            });
            _timeline?.SetDuration(Model.TotalDuration);
            LastNote = "已加入拍摄镜头";
            Debug.Log($"[Timeline] clip={shot.shotId} layer=Camera row=0");
            BuildContent();
        }

        public void AddClipToActiveTrack()
        {
            Model = _controller?.model ?? Model;
            if (Model == null) return;
            int idx = Model.Count + 1;
            var clip = new TimelineClipDto
            {
                clipId = $"manual_{_activeLayer}_{idx}",
                shotId = $"SH_{idx:00}",
                primaryLayer = _activeLayer,
                durationSeconds = 4.0f,
                intent = $"新增{GetLayerName(_activeLayer)}片段"
            };
            Model.Add(clip);
            if (_timeline != null) _timeline.SetDuration(Model.TotalDuration);
            LastNote = $"已创建{GetLayerName(_activeLayer)}片段";
            BuildContent();
        }

        internal void AddRecordedTake(ActorTake take)
        {
            Model = _controller?.model ?? Model;
            if (Model == null) return;
            var clip = new TimelineClipDto
            {
                clipId = take.takeId + "_" + System.Guid.NewGuid().ToString("N"),
                primaryLayer = TimelineTrackLayer.Actor,
                actorId = take.actorId,
                actorTake = take.Clone(),
                durationSeconds = take.duration,
                intent = "演员实录"
            };
            Model.Add(clip);
            if (_timeline != null) _timeline.SetDuration(Model.TotalDuration);
            _activeLayer = clip.primaryLayer;
            LastNote = $"已加入演员实录 · {take.actorId}";
            BuildContent();
        }

        /// <summary>主控行块：填充统一 #2E3238，层级靠左缘竖条；选中 = 块底 #191B1F + 2px 金框 + 竖条加宽 5px。</summary>
        private RectTransform BuildClipBlock(TimelineClipDto clip, int index, TimelineTrackLayer kind, float x, float width, bool selected)
        {
            var rect = Panel(_layerTracks[(int)kind], "Clip_" + index, new Vector2(x, 0f),
                new Vector2(width, TrackHeight), selected ? BlockFillSelected : BlockFill);
            AddFrame(rect, selected ? GoldFrame : BlockOutline, selected ? 2f : 1f);
            float stripeW = selected ? 5f : 3f;
            var stripe = Panel(rect, "Stripe", new Vector2(-(width - stripeW) * 0.5f, 0f),
                new Vector2(stripeW, TrackHeight), LayerColors[(int)kind]);
            stripe.GetComponent<Image>().raycastTarget = false;
            rect.gameObject.AddComponent<TimelineClipDrag>().Bind(this, index);
            var label = Label(rect, "ClipLabel", ClipText(clip, index, kind, width), Vector2.zero,
                new Vector2(Mathf.Max(1f, width - 14f), 28f), 14, selected ? PaperWhite : EmptyText);
            if (selected) label.fontStyle = TMPro.FontStyles.Bold;
            var trim = Panel(rect, "Trim", new Vector2(-4f, 0f), new Vector2(12f, TrackHeight), GoldFrame);
            trim.gameObject.AddComponent<TimelineTrimHandle>().Bind(this, index);
            return rect;
        }

        private static void AddFrame(RectTransform target, Color color, float thickness)
        {
            var outline = target.gameObject.AddComponent<Outline>();
            outline.effectColor = color;
            outline.effectDistance = new Vector2(thickness, -thickness);
        }

        private static string ClipText(TimelineClipDto clip, int index, TimelineTrackLayer kind, float width)
        {
            string number = (index + 1).ToString("00");
            if (width < 32f) return string.Empty;
            if (width < 68f) return number;
            if (kind == TimelineTrackLayer.Camera) return "镜头 " + number;
            if (kind == TimelineTrackLayer.Actor && !string.IsNullOrWhiteSpace(clip.actorId)) return "表演 " + number;
            return GetLayerName(kind) + " " + number;
        }
    }
}
