using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using NUnit.Framework;
using ShotField.Core;
using ShotField.Export;
using ShotField.RuntimeUI;
using ShotField.Studio;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ShotField.Tests.PlayMode
{
    public sealed partial class StudioUpgradePlayTests
    {
        [UnityTest]
        public IEnumerator WorldOrb_ReleaseGating_UnfoldsToTabletop_Enters1to1_AndPreservesStateOnReturn()
        {
            _h.CreateMainCamera();
            var tabletop = _h.Track(new GameObject("OrbTabletop")).AddComponent<TabletopDirector>();
            tabletop.TabletopAnchor.position = new Vector3(0f, 0.89f, 1.2f);
            tabletop.currentMode = TabletopDirector.ScaleMode.TabletopMini;

            var orbDirector = _h.Track(new GameObject("OrbDirector")).AddComponent<SceneOrbDirector>();
            orbDirector.tabletop = tabletop;
            var orbGo = _h.Track(new GameObject("Orb_Street"));
            orbGo.transform.position = new Vector3(0.4f, 0.96f, 1.0f);
            var orb = orbGo.AddComponent<SceneOrb>();
            orb.orbId = "street";
            orbDirector.Register(orb);

            var handProbe = _h.Track(new GameObject("HandProbe")).transform;
            handProbe.position = orbGo.transform.position + new Vector3(0.05f, 0f, 0f);
            var bridge = WorldOrbHandBridge.Instance
                ?? _h.Track(new GameObject("[WorldOrbBridge_Test]")).AddComponent<WorldOrbHandBridge>();
            bridge.HandOverride = handProbe;
            yield return null;
            yield return null;

            Assert.AreEqual("snapped", bridge.State);
            Assert.AreNotEqual("street", orbDirector.ActiveOrb,
                "Proximity above tabletop without grab/pinch release must NOT auto-expand");

            bridge.ReleaseToTable();
            yield return null;
            Assert.AreEqual("expanded", bridge.State);
            Assert.AreEqual("street", orbDirector.ActiveOrb);

            var actor = _h.Track(new GameObject("OrbActor")).AddComponent<ActorNavigator>();
            var lib = _h.Track(new GameObject("OrbLib")).AddComponent<ShotLibrary>();
            orbDirector.EnterImmersive();
            yield return null;
            Assert.AreEqual(TabletopDirector.ScaleMode.Immersive1to1, tabletop.currentMode);

            actor.transform.position = new Vector3(0.5f, 0f, 1.8f);
            var shot = lib.CreateShot(SceneCaptureMode.Current, "1to1Edit");
            tabletop.SwitchMode(TabletopDirector.ScaleMode.TabletopMini);
            yield return null;

            Assert.AreEqual(TabletopDirector.ScaleMode.TabletopMini, tabletop.currentMode);
            Assert.AreEqual("street", orbDirector.ActiveOrb);
            Assert.AreEqual(1, lib.Count);
            Assert.AreEqual(shot.shotId, lib.Shots[0].shotId);
            Assert.Less(Vector3.Distance(new Vector3(0.5f, 0f, 1.8f), actor.transform.position), 0.001f);
        }

        [UnityTest]
        [Ignore("SC01_Main 未进构建清单（EditorBuildSettings 仅启用 SP01_MVP），该场景在 Unity 内无法 LoadSceneAsync；本用例依赖 StudioEnvironment / TabletopDirector / SpatialWorkbench，SP01_MVP 中均不存在。待路线回切 SC01_Main 或补 SP01 等价链路后恢复。")]
        public IEnumerator Sc01Main_EndToEndUserPath_CapturesScreenshotsMetricsAndExports()
        {
            var asyncLoad = SceneManager.LoadSceneAsync("SC01_Main", LoadSceneMode.Single);
            while (asyncLoad != null && !asyncLoad.isDone) yield return null;
            for (int i = 0; i < 6; i++) yield return null;

            var env = StudioEnvironment.Instance;
            var tabletop = UnityEngine.Object.FindAnyObjectByType<TabletopDirector>();
            var wb = UnityEngine.Object.FindAnyObjectByType<SpatialWorkbench>();
            Assert.IsNotNull(env, "StudioEnvironment missing in SC01_Main");
            Assert.IsNotNull(tabletop, "TabletopDirector missing in SC01_Main");
            Assert.IsNotNull(wb, "SpatialWorkbench missing in SC01_Main");
            Assert.IsNotNull(wb.library, "ShotLibrary missing on SpatialWorkbench");
            Assert.IsNotNull(wb.monitor, "SpatialMonitor missing on SpatialWorkbench");

            string outDir = Environment.GetEnvironmentVariable("SHOTFIELD_E2E_OUT_DIR");
            if (string.IsNullOrEmpty(outDir))
                outDir = Path.Combine(Application.temporaryCachePath, "UpgradeE2E");
            Directory.CreateDirectory(outDir);

            using var drawRec = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            using var passRec = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            using var triRec = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");

            var sw = new Stopwatch();
            var switchTimes = new List<string>();
            foreach (var pair in new[] { ("daylight", "01_Daylight"), ("forge", "02_Forge_Dark"), ("command", "03_Command_Dark"), ("daylight", "04_Daylight_Restored") })
            {
                sw.Restart();
                env.Apply(pair.Item1);
                yield return new WaitForEndOfFrame();
                sw.Stop();
                switchTimes.Add($"{pair.Item1}:{sw.Elapsed.TotalMilliseconds:F1}ms");
                CaptureViewIfGpu(Path.Combine(outDir, pair.Item2 + ".png"));
            }

            tabletop.SwitchMode(TabletopDirector.ScaleMode.Immersive1to1);
            yield return new WaitForEndOfFrame();
            var shotCam = wb.library.ShotCamera != null ? wb.library.ShotCamera : Camera.main;
            var movingShot = wb.library.CreateShot(SceneCaptureMode.Current, "E2E Moving Shot");
            movingShot.trajectory = CameraMotionPresets.CreatePreset(CameraMotionType.DollyPush, shotCam.transform.position, 1.5f);
            string zipPath = Path.Combine(outDir, "e2e_dynamic_pack.zip");
            SpatialStudioLayout.ExportDynamicOrStatic(wb, movingShot, wb.monitor, zipPath);
            Assert.IsTrue(ShotPackageDynamicExporter.VerifyDynamicZipPackage(zipPath, out int frameCount, out _));
            Assert.GreaterOrEqual(frameCount, 2);

            if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
            {
                byte[] shotPng = FrameExportUtility.RenderCameraToPng(shotCam, 640, 360, preserveClear: true);
                File.WriteAllBytes(Path.Combine(outDir, "05_1to1_Shot.png"), shotPng);
            }

            if (VideoExportSession.PlatformSupported(out _))
            {
                float[] stereo = TimelineAudioRenderer.RenderStereo48k(0.2f, null);
                Assert.Greater(stereo.Length, 0);
            }

            tabletop.SwitchMode(TabletopDirector.ScaleMode.TabletopMini);
            yield return null;

            long drawCalls = drawRec.Valid ? drawRec.LastValue : -1;
            long setPasses = passRec.Valid ? passRec.LastValue : -1;
            long tris = triRec.Valid ? triRec.LastValue : -1;
            float frameMs = Time.unscaledDeltaTime * 1000f;
            long allocMb = Profiler.GetTotalAllocatedMemoryLong() / (1024 * 1024);
            long gcMb = GC.GetTotalMemory(false) / (1024 * 1024);
            string summary = $"{{\"frameTimeMs\":{frameMs:F2},\"drawCalls\":{drawCalls},\"setPassCalls\":{setPasses},\"triangles\":{tris},\"allocMb\":{allocMb},\"gcMb\":{gcMb},\"themeSwitch\":\"{string.Join(";", switchTimes)}\"}}";
            File.WriteAllText(Path.Combine(outDir, "e2e_metrics.json"), summary);
            UnityEngine.Debug.Log("[E2E-METRICS] " + summary);
        }

        private static void CaptureViewIfGpu(string path)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || Camera.main == null) return;
            var cam = Camera.main;
            var rt = RenderTexture.GetTemporary(640, 360, 24, RenderTextureFormat.ARGB32);
            var tex = new Texture2D(640, 360, TextureFormat.RGB24, false);
            var prev = RenderTexture.active;
            var prevTarget = cam.targetTexture;
            try
            {
                cam.targetTexture = rt;
                var req = new RenderPipeline.StandardRequest { destination = rt };
                if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req);
                else cam.Render();
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, 640, 360), 0, 0);
                tex.Apply(false);
                File.WriteAllBytes(path, tex.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = prev;
                cam.targetTexture = prevTarget;
                UnityEngine.Object.Destroy(tex);
                RenderTexture.ReleaseTemporary(rt);
            }
        }

        private static int CountActiveThemeRoots(Transform envTransform)
        {
            int count = 0;
            for (int i = 0; i < envTransform.childCount; i++)
                if (envTransform.GetChild(i).name.StartsWith("[StudioTheme_")) count++;
            return count;
        }

        private static bool HasAnyActiveThemeRoot(Transform envTransform)
        {
            for (int i = 0; i < envTransform.childCount; i++)
            {
                var child = envTransform.GetChild(i);
                if (child.name.StartsWith("[StudioTheme_") && child.gameObject.activeInHierarchy) return true;
            }
            return false;
        }
    }
}
