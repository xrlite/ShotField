// Sp01ExportBridge 的成片出口（partial）：把 Core 的 IPrevisVideoRecorder 接到 SP01 的影视相机上。
//
// 录制器本身是 Assets/Scripts/Export/VideoRecorderController（IPrevisVideoRecorder 的既有实现），
// 这里只负责挂载、按轨迹寻道、以及把回执里的实际路径与字节数打出来。
// 审片对照走 Core 的 VideoComparisonPlayer，同样只做挂载与喂路径。

using ShotField.Core;
using ShotField.Export;
using UnityEngine;

namespace ShotField.SP01
{
    public sealed partial class Sp01ExportBridge
    {
        [Tooltip("留空自动取同物体上的 VideoRecorderController")]
        public VideoRecorderController recorder;
        [Tooltip("留空自动取同物体上的 VideoComparisonPlayer")]
        public VideoComparisonPlayer comparison;
        [Tooltip("成片时长（秒）；0 表示按当前机位轨迹全长")]
        public float videoSeconds = 3f;

        public string LastVideoPath { get; private set; }

        /// <summary>Core 录制接口的唯一实现入口；缺组件时按需补挂，不改录制器本身。</summary>
        public IPrevisVideoRecorder PrevisRecorder => EnsurePrevisRecorder();

        IPrevisVideoRecorder EnsurePrevisRecorder()
        {
            if (recorder == null) recorder = GetComponent<VideoRecorderController>();
            if (recorder == null) recorder = gameObject.AddComponent<VideoRecorderController>();
            return recorder;
        }

        VideoComparisonPlayer EnsureComparison()
        {
            if (comparison == null) comparison = GetComponent<VideoComparisonPlayer>();
            if (comparison == null) comparison = gameObject.AddComponent<VideoComparisonPlayer>();
            return comparison;
        }

        /// <summary>沿当前机位轨迹录一段成片；每帧由 seek 把相机摆到轨迹对应时刻。</summary>
        public void ExportTimelineVideo(float seconds)
        {
            ResolveRefs();
            var cam = FilmCamera;
            var rec = EnsurePrevisRecorder();
            if (rig == null || cam == null)
            {
                Note("[SP01EXP] 成片：缺 Sp01ShotRig 或影视相机。");
                return;
            }
            string active = rig.ActiveCamera;
            var traj = rig.TrajectoryOf(active);
            float dur = traj != null ? traj.totalDuration : 0f;
            float total = seconds > 0f ? seconds : Mathf.Max(0.5f, dur);
            rec.ExportTimeline(cam, total,
                t => rig.Cut(active, Mathf.Clamp(t, 0f, dur)),
                ReportVideo);
        }

        void ReportVideo(bool ok, string message)
        {
            var result = recorder != null ? recorder.LastResult : null;
            if (!ok || result == null || !result.Ok)
            {
                Note("[SP01EXP] 成片失败：" + (result != null ? result.ErrorMessage : message));
                return;
            }
            LastVideoPath = result.AbsolutePath;
            Note("[SP01EXP] 成片 path=" + result.AbsolutePath + " bytes=" + result.ByteSize +
                 " frames=" + result.FrameCount + " durationMs=" + result.DurationMs);
        }

        /// <summary>把刚导出的成片交给对照播放器回看。</summary>
        public void ReviewLastVideo()
        {
            if (string.IsNullOrEmpty(LastVideoPath))
            {
                Note("[SP01EXP] 审片：还没有成片。");
                return;
            }
            var player = EnsureComparison();
            player.LoadVideo(LastVideoPath);
            player.Play();
            Note("[SP01EXP] 审片：已载入 " + LastVideoPath);
        }
    }
}
