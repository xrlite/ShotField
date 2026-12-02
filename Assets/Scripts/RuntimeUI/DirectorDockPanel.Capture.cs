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
