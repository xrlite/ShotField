#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Reflection;
using ShotField.Core;
using ShotField.RuntimeUI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace ShotField.EditorTools
{
    /// <summary>验收五轨时间轴播放状态、分段跳转、回看缩略图与机位恢复。</summary>
    public static class TimelinePlaybackReviewVerifier
    {
        private const int Expected = 7;

        [MenuItem("ShotField/Verifiers/Run Timeline Playback Review Verifier")]
        public static void Run()
        {
            int passed = 0;
            var root = new GameObject("[TimelinePlaybackReviewVerifier]");
            var deps = new GameObject("Deps");
            Texture2D frameA = null, frameB = null;
            try
            {
                var head = new GameObject("Head");
                head.transform.position = new Vector3(0f, 1.6f, 0f);
                var registry = root.AddComponent<BlockPanelRegistry>(); registry.headAnchor = head.transform;
                var cameraGo = new GameObject("Camera"); cameraGo.transform.SetParent(deps.transform, false);
                var camera = cameraGo.AddComponent<Camera>();
                var monitor = deps.AddComponent<SpatialMonitor>(); monitor.sourceCamera = camera;
                var recorder = deps.AddComponent<CameraMotionRecorder>();
                recorder.filmCamera = camera;
                var raw = new CameraTrajectory();
                raw.AddPoint(0f, Vector3.zero, Quaternion.identity);
                raw.AddPoint(10f, Vector3.forward * 5f, Quaternion.identity);
                recorder.rawTrajectory = raw; recorder.smoothedTrajectory = raw.Clone();
                var timeline = deps.AddComponent<DirectorTimeline>(); timeline.cameraRecorder = recorder;
                var controller = deps.AddComponent<ChainTimelineController>(); controller.timeline = timeline;
                var browser = deps.AddComponent<PropBrowserUI>(); browser.sceneRoot = deps.transform;
                var workspace = root.AddComponent<ThreeCardWorkspace>();
                workspace.useSceneDependencies = false; workspace.monitor = monitor; workspace.timeline = timeline;
                workspace.browser = browser; workspace.timelineController = controller; workspace.BuildCards();
                var card = workspace.GetCard(ThreeCardWorkspace.TimelineId);
                var view = card.GetComponent<TimelineCardView>();

                Check("时间轴大卡暴露五层轨道", view != null && TimelineCardView.LayerNames.Length == 5, ref passed);
                bool probes = true;
                for (int i = 0; i < 5; i++)
                {
                    var layer = (TimelineTrackLayer)i;
                    probes &= view.BindSpatialProbe(0, layer, "target_" + i, new Vector3(i, 0f, 0f));
                    probes &= view.TryGetSpatialProbe(0, layer, out _);
                }
                Check("五层轨道均可绑定真实空间探针", probes, ref passed);

                timeline.Seek(0f);
                Vector3 start = camera.transform.position;
                bool playEvent = false;
                timeline.OnPlayStateChanged += state => playEvent |= state;
                view.Play();
                MethodInfo update = typeof(DirectorTimeline).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic);
                update.Invoke(timeline, null);
                Check("大卡播放进入 Playing 并推进时间", timeline.isPlaying && timeline.currentTime > 0f && playEvent, ref passed);
                timeline.Seek(timeline.duration);
                Vector3 end = camera.transform.position;
                Check("播放寻道真实驱动机位轨迹", Vector3.Distance(start, end) > 1f, ref passed);
                controller.JumpToClip(2);
                Check("分段跳转同步游标并发布段切换", controller.CurrentClipIndex == 2 &&
                    Mathf.Abs(timeline.currentTime - controller.model.StartTime(2)) < 0.001f, ref passed);
                timeline.Stop();

                var library = deps.AddComponent<ShotLibrary>(); library.ShotCamera = camera;
                var shotA = new ShotData { shotId = "SC01-TEST-A", revision = 1 };
                shotA.camera.position = new Vector3(1f, 2f, 3f);
                var shotB = new ShotData { shotId = "SC01-TEST-B", revision = 2 };
                shotB.camera.position = new Vector3(-4f, 2.5f, 6f);
                library.AddLoaded(shotA); library.AddLoaded(shotB);
                var workbench = deps.AddComponent<SpatialWorkbench>(); workbench.library = library; workbench.monitor = monitor;
                frameA = new Texture2D(16, 16, TextureFormat.RGBA32, false); frameA.SetPixels(new Color[256]);
                frameB = new Texture2D(16, 16, TextureFormat.RGBA32, false); frameB.SetPixels(new Color[256]);
                var frames = (Dictionary<ShotData, Texture2D>)typeof(SpatialWorkbench)
                    .GetField("referenceFrames", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(workbench);
                frames[shotA] = frameA; frames[shotB] = frameB;

                var monitorCard = workspace.GetCard(ThreeCardWorkspace.MonitorId).GetComponent<MonitorCardView>();
                typeof(MonitorCardView).GetField("_workbench", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(monitorCard, workbench);
                monitorCard.ShowReviewWall("TEST-RECEIPT");
                var panel = monitorCard.transform.Find("ShotReviewWall");
                var tiles = monitorCard.GetComponentsInChildren<RawImage>(true);
                int frameCount = 0;
                foreach (var image in tiles) if (image.texture == frameA || image.texture == frameB) frameCount++;
                Debug.Log($"[TIMELINE-REVIEW] review panel={panel != null} active={panel != null && panel.gameObject.activeSelf} frames={frameCount} tiles={tiles.Length}");
                Check("回看墙展示两张真实参考帧", panel != null && panel.gameObject.activeSelf && frameCount == 2, ref passed);

                camera.transform.position = Vector3.zero;
                workbench.SelectShot(shotB);
                Check("选择回看镜头恢复已保存机位", Vector3.Distance(camera.transform.position, shotB.camera.position) < 0.001f, ref passed);
            }
            catch (Exception ex)
            {
                Debug.LogError("[TIMELINE-REVIEW] " + ex);
            }
            finally
            {
                if (frameA != null) UnityEngine.Object.DestroyImmediate(frameA);
                if (frameB != null) UnityEngine.Object.DestroyImmediate(frameB);
                UnityEngine.Object.DestroyImmediate(deps);
                UnityEngine.Object.DestroyImmediate(root);
            }
            string result = passed == Expected ? "PASS" : "FAIL";
            Debug.Log($"TIMELINE-REVIEW-RESULT={result} ({passed}/{Expected})");
            if (result == "FAIL" && Application.isBatchMode) EditorApplication.Exit(1);
        }

        private static void Check(string label, bool ok, ref int passed)
        {
            if (ok) { passed++; Debug.Log("[TIMELINE-REVIEW] PASS: " + label); }
            else Debug.LogError("[TIMELINE-REVIEW] FAIL: " + label);
        }
    }
}
#endif
