using System.Collections.Generic;
using System.IO;
using ShotField.Core;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 空间双屏人体工学排布与离线样片兜底工具（Task C & Task B 采样器）。
    /// </summary>
    public static class SpatialStudioLayout
    {
        public static string ResolveReferenceClipPath(string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName)) return null;
            string path = Path.Combine(Application.streamingAssetsPath, "ReferenceClips", fileName);
            return File.Exists(path) ? path : null;
        }

        public static void ApplyDualScreenLayout(SpatialWorkbench wb, bool expandReview)
        {
            if (wb == null || wb.monitor == null || wb.monitor.monitorDisplay == null) return;
            var review = wb.GetComponent<VideoReviewPanel>();
            if (review != null)
            {
                review.ApplyMode(expandReview
                    ? ComparisonDisplayMode.SideBySideSplit
                    : ComparisonDisplayMode.PictureInPicture);
            }
        }

        public static string ExportDynamicOrStatic(
            SpatialWorkbench wb,
            ShotData shot,
            SpatialMonitor monitor,
            string outputZipPath)
        {
            var library = wb.library;
            var camera = monitor.sourceCamera;
            var previousCamera = ShotCameraState.FromCamera(camera);
            var previousSnapshot = library.CaptureSnapshot();
            var timeline = wb.GetComponent<DirectorTimeline>();
            bool wasPlaying = timeline != null && timeline.isPlaying;
            if (wasPlaying) timeline.Pause();
            try
            {
                library.ApplySnapshot(shot.snapshot);
                shot.camera.ApplyTo(camera);
                var actor = FindTakeActor(shot.take, camera.gameObject.scene);
                bool movingCamera = shot.trajectory?.Count > 1;
                if (movingCamera || actor != null)
                {
                    float duration = movingCamera ? shot.trajectory.totalDuration : shot.take.duration;
                    int fps = Mathf.Clamp(Mathf.FloorToInt(36f / Mathf.Max(0.1f, duration)), 1, 12);
                    int count = Mathf.Clamp(Mathf.CeilToInt(duration * fps), 2, 36);
                    var frames = new List<byte[]>(count);
                    for (int i = 0; i < count; i++)
                    {
                        float time = Mathf.Lerp(0f, duration, (float)i / (count - 1));
                        if (movingCamera)
                        {
                            var pose = shot.trajectory.Evaluate(time);
                            camera.transform.SetPositionAndRotation(pose.position, pose.rotation);
                            camera.fieldOfView = pose.fieldOfView;
                        }
                        if (actor != null)
                        {
                            var pose = shot.take.Evaluate(time);
                            actor.SetPositionAndRotation(pose.position, pose.rotation);
                        }
                        frames.Add(RuntimeClayCapture.Capture(monitor));
                    }
                    ShotPackageDynamicExporter.ExportDynamicPackageToFile(shot, frames, outputZipPath, fps);
                    return $"已生成镜头护照参考包，含 {frames.Count} 帧参考画面";
                }
                ShotPackageExporter.ExportPackageToFile(shot, RuntimeClayCapture.Capture(monitor), outputZipPath);
                return "已生成镜头护照参考包";
            }
            finally
            {
                library.ApplySnapshot(previousSnapshot);
                previousCamera.ApplyTo(camera);
                monitor.RequestRender();
                if (wasPlaying) timeline.Play();
            }
        }

        private static Transform FindTakeActor(ActorTake take, UnityEngine.SceneManagement.Scene scene)
        {
            if (take == null || take.Count < 2 || string.IsNullOrWhiteSpace(take.actorId)) return null;
            foreach (var marker in SemanticMarker.All())
                if (marker.gameObject.scene == scene && marker.markerId == take.actorId &&
                    (marker.kind == SemanticMarker.Kind.ActorPrimary || marker.kind == SemanticMarker.Kind.ActorSecondary))
                    return marker.transform;
            return null;
        }
    }
}
