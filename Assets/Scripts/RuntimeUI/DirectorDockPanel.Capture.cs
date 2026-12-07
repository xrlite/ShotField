using System.Collections.Generic;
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
            var director = FindAnyObjectByType<DirectorTimeline>();
            shot.take = director?.CaptureActorTake();
            if (director?.cameraRecorder?.ActiveTrajectory?.Count > 1)
                director.cameraRecorder.ApplyToShot(shot);
            bench.SavePassport();
            if (shot.savedRevision <= 0) return "镜头已拍下，护照保存失败";
            WelcomeHubProjectState.RegisterSavedShot(shot);
            timeline.AddCapturedShot(shot);
            // A1：拍摄落盘后立即把时间轴最新 chain 装填到导演时间轴。
            // 原链路只写 controller.model，EditingChain 要等 Wire()（Start/Bind/Play）才刷新，
            // 导致导出判据读到 null 或旧容器。此处在同步点直接对齐，非轮询。
            if (director != null && timeline.Model != null) director.EditingChain = timeline.Model;
            AudioDirector.PlaySfx(SfxId.Shutter, camera.transform.position);
            string script = _scriptField != null ? _scriptField.text : WelcomeHubProjectState.PendingScriptText;
            bool projectSaved = WelcomeHubProjectState.SaveProjectMetadata(script, WelcomeHubProjectState.IsNonInteriorScope);
            return projectSaved ? "镜头已保存并加入时间轴" : "镜头已保存 · 项目保存失败，请重试";
        }

        private readonly struct SavedCameraRange
        {
            public readonly ShotData Shot;
            public readonly float SourceStart;
            public readonly float Length;

            public SavedCameraRange(ShotData shot, float sourceStart, float length)
            {
                Shot = shot;
                SourceStart = sourceStart;
                Length = length;
            }
        }

        private static List<SavedCameraRange> BuildExportRanges(ShotLibrary library,
            TimelineChainModel chain, out float totalLength)
        {
            var result = new List<SavedCameraRange>();
            float laneTime = 0f;
            totalLength = 0f;
            foreach (var clip in chain.clips)
            {
                if (clip == null || clip.primaryLayer != TimelineTrackLayer.Camera) continue;
                float length = Mathf.Max(0.1f, clip.durationSeconds);
                var shot = library.Find(clip.shotId);
                if (shot?.camera != null && shot.savedRevision > 0)
                {
                    result.Add(new SavedCameraRange(shot, laneTime, length));
                    totalLength += length;
                }
                laneTime += length;
            }
            return result;
        }

        private static void SeekExportFrame(ShotLibrary library, DirectorTimeline director,
            List<SavedCameraRange> ranges, float time)
        {
            foreach (var range in ranges)
            {
                if (time < range.Length)
                {
                    library.ApplySnapshot(range.Shot.snapshot);
                    director.SeekForExport(range.SourceStart + time, range.Shot, time);
                    return;
                }
                time -= range.Length;
            }
        }

        private void ToggleDirectorGrid()
        {
            var cards = FindAnyObjectByType<ThreeCardWorkspace>();
            bool openingMonitor = cards != null && !cards.IsOpen(ThreeCardWorkspace.MonitorId);
            if (openingMonitor) cards.ShowCard(ThreeCardWorkspace.MonitorId);
            SetStatus(_shooter.ToggleFramingGrid());
            if (openingMonitor) Close();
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
            if (director.EditingChain?.clips == null)
            { info.text = "请先从实拍页拍下至少一个镜头"; return; }
            var library = bench.library;
            var ranges = BuildExportRanges(library, director.EditingChain, out float seconds);
            if (ranges.Count == 0)
            { info.text = "请先从实拍页拍下至少一个镜头"; return; }
            if (!ranges.Exists(range => ShotSubjectInFrame.Evaluate(range.Shot)))
            { info.text = "主体未入画，已取消导出（请重选机位或走位）"; return; }

            float previousTime = director.currentTime;
            bool wasPlaying = director.isPlaying;
            var previousMode = table != null ? table.currentMode : TabletopDirector.ScaleMode.Immersive1to1;
            if (table != null && previousMode == TabletopDirector.ScaleMode.TabletopMini)
                table.SwitchMode(TabletopDirector.ScaleMode.Immersive1to1);
            if (wasPlaying) director.Pause();
            var previousScene = library.CaptureSnapshot();
            var previousCamera = library.CaptureCamera();
            bool previousRoam = _roam != null && _roam.freeRoamEnabled;
            if (_roam != null) _roam.freeRoamEnabled = false;
            var audioCues = BuildExportAudioCues(director.EditingChain, ranges);
            ExportMessage = $"正在导出 {ranges.Count} 个已拍镜头 · {seconds:0.#} 秒";
            if (info != null) info.text = ExportMessage;
            recorder.ExportTimeline(library.ShotCamera, seconds,
                time => SeekExportFrame(library, director, ranges, time), (success, message) =>
            {
                if (director != null)
                {
                    director.ReleaseExportActorPose();
                    director.Seek(previousTime);
                }
                if (library != null)
                {
                    library.ApplySnapshot(previousScene);
                    previousCamera.ApplyTo(library.ShotCamera);
                }
                if (_roam != null) _roam.freeRoamEnabled = previousRoam;
                if (table != null && table.currentMode != previousMode) table.SwitchMode(previousMode);
                if (director != null && wasPlaying) director.Play();
                // 切换尺度会重建出片页，旧 info 可能已销毁；值先落字段，重进页面由 BuildPage5Export 回填。
                ExportMessage = success ? "视频已保存  |  " + message : "导出失败  |  " + message;
                if (info != null) info.text = ExportMessage;
                SetStatus(success ? "视频已保存" : "导出失败");
            }, audioCues);
        }

        private static TimelineAudioCue[] BuildExportAudioCues(TimelineChainModel chain, List<SavedCameraRange> ranges)
        {
            var cues = new List<TimelineAudioCue>();
            float cutTime = 0f;
            for (int i = 0; i < ranges.Count; i++)
            {
                cues.Add(new TimelineAudioCue { clipKey = "Shutter", startTime = cutTime, duration = 0.35f, gain = 0.25f });
                cutTime += ranges[i].Length;
            }
            if (chain?.clips != null)
            {
                for (int i = 0; i < chain.clips.Count; i++)
                {
                    var clip = chain.clips[i];
                    if (clip == null || clip.primaryLayer != TimelineTrackLayer.Audio) continue;
                    string key = !string.IsNullOrEmpty(clip.actionTag) ? clip.actionTag
                        : (!string.IsNullOrEmpty(clip.shotId) ? clip.shotId : clip.clipId);
                    cues.Add(new TimelineAudioCue
                    {
                        clipKey = key,
                        startTime = chain.StartTime(i),
                        duration = Mathf.Max(0.1f, clip.durationSeconds),
                        gain = 0.45f
                    });
                }
            }
            return cues.ToArray();
        }
    }
}
