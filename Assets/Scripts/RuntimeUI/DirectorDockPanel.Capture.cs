using ShotField.Core;
using TMPro;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    public sealed partial class DirectorDockPanel
    {
        private string CaptureDirectorShot()
        {
            var bench = FindAnyObjectByType<SpatialWorkbench>();
            var camera = bench?.library?.ShotCamera;
            if (camera == null || camera == Camera.main) return "请先打开片场摄影机";
            var cards = FindAnyObjectByType<ThreeCardWorkspace>();
            var timeline = cards?.GetCard(ThreeCardWorkspace.TimelineId)?.GetComponent<TimelineCardView>();
            if (timeline == null) return "时间轴暂不可用";
            int previousCount = bench.library.Count;
            bench.CreateNewShot();
            var shot = bench.SelectedShot;
            if (bench.library.Count <= previousCount || shot == null) return "未能拍下当前机位";
            bench.SavePassport();
            if (shot.savedRevision <= 0) return "镜头已拍下，护照保存失败";
            WelcomeHubProjectState.SaveProjectMetadata(_scriptField.text, WelcomeHubProjectState.IsNonInteriorScope);
            timeline.AddCapturedShot(shot);
            AudioDirector.PlaySfx(SfxId.Shutter, camera.transform.position);
            return "镜头已保存并加入时间轴";
        }

        /// <summary>任一已保存机位里只要有演员躯干落在画幅安全区，就允许导出。</summary>
        private static bool HasSubjectInFrame(ShotLibrary library)
        {
            if (library == null) return false;
            var markers = SemanticMarker.All(FindObjectsInactive.Include);
            foreach (var marker in markers)
            {
                if (marker == null || !marker.gameObject.activeInHierarchy) continue;
                if (marker.kind != SemanticMarker.Kind.ActorPrimary &&
                    marker.kind != SemanticMarker.Kind.ActorSecondary) continue;
                // 演员 pivot 在脚底；取躯干中心作为主体代表点，快照存的也是脚底位。
                var subject = marker.transform.position + Vector3.up * 1.2f;
                foreach (var shot in library.Shots)
                {
                    if (shot?.camera == null) continue;
                    if (shot.camera.TryProjectToViewport(subject, out var vp) &&
                        vp.x >= 0.05f && vp.x <= 0.95f && vp.y >= 0.05f && vp.y <= 0.95f)
                        return true;
                }
            }
            return false;
        }

        private void ToggleDirectorGrid()
        {
            FindAnyObjectByType<ThreeCardWorkspace>()?.ShowCard(ThreeCardWorkspace.MonitorId);
            SetStatus(_shooter.ToggleFramingGrid());
        }

        private void ExportDirectorVideo(TMP_Text info)
        {
            var bench = FindAnyObjectByType<SpatialWorkbench>();
            var director = FindAnyObjectByType<DirectorTimeline>();
            var table = FindAnyObjectByType<TabletopDirector>();
            var recorder = System.Array.Find(FindObjectsByType<MonoBehaviour>(),
                component => component is IPrevisVideoRecorder) as IPrevisVideoRecorder;
            if (director == null || bench?.library?.ShotCamera == null || recorder == null)
            { info.text = "视频导出暂不可用"; return; }
            if (recorder.IsRecording) return;
            if (!director.HasSavedCameraClip)
            { info.text = "请先从实拍页拍下至少一个镜头"; return; }
            // 主体入画硬闸：复用 ShotCameraState 的投影判据，护照里没有任何演员在画幅内就不出片。
            if (!HasSubjectInFrame(bench.library))
            { info.text = "主体未入画，已取消导出（请重选机位或走位）"; return; }

            float previousTime = director.currentTime;
            bool wasPlaying = director.isPlaying;
            var previousMode = table != null ? table.currentMode : TabletopDirector.ScaleMode.Immersive1to1;
            if (table != null && previousMode == TabletopDirector.ScaleMode.TabletopMini)
                table.SwitchMode(TabletopDirector.ScaleMode.Immersive1to1);
            if (wasPlaying) director.Pause();
            info.text = "正在导出 16:9 视频…";
            recorder.ExportTimeline(bench.library.ShotCamera, director.duration, director.Seek, (success, message) =>
            {
                if (director != null)
                {
                    director.Seek(previousTime);
                    if (wasPlaying) director.Play();
                }
                if (table != null && table.currentMode != previousMode) table.SwitchMode(previousMode);
                if (info != null) info.text = success ? "视频已保存  |  " + message : "导出失败  |  " + message;
            });
        }
    }
}
