using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;
using ShotField.Core;
using ShotField.RuntimeUI;
using ShotField.Studio;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace ShotField.Tests.PlayMode
{
    [TestFixture]
    public sealed partial class StudioUpgradePlayTests
    {
        private PlayModeTestHelpers _h;
        private string _savedThemePref;

        [SetUp]
        public void SetUp()
        {
            _h = new PlayModeTestHelpers();
            _savedThemePref = PlayerPrefs.GetString("ShotField.StudioTheme.v1", "daylight");
        }

        [TearDown]
        public void TearDown()
        {
            if (DirectorCutaway.Instance != null)
            {
                DirectorCutaway.Instance.ClearShotVisibility();
                DirectorCutaway.Instance.ObserverOverride = null;
                DirectorCutaway.Instance.ObserverCutaway = true;
            }
            if (WorldOrbHandBridge.Instance != null)
            {
                WorldOrbHandBridge.Instance.HandOverride = null;
                WorldOrbHandBridge.Instance.Release();
            }
            if (StudioEnvironment.Instance != null)
                StudioEnvironment.Instance.Apply(string.IsNullOrEmpty(_savedThemePref) ? "daylight" : _savedThemePref);
            _h.CleanupAll();
        }

        [UnityTest]
        public IEnumerator StudioThemeSwitching_PreservesWorldState_ZeroLeaks_AndAdaptsUiKit()
        {
            _h.CreateMainCamera();
            _h.CreateEventSystemWithXRUI();

            var libGo = _h.Track(new GameObject("ShotLib"));
            var library = libGo.AddComponent<ShotLibrary>();
            var shotCam = _h.Track(new GameObject("ShotCam")).AddComponent<Camera>();
            shotCam.enabled = false;
            library.ShotCamera = shotCam;

            var actorGo = _h.Track(new GameObject("Actor_A"));
            actorGo.transform.position = new Vector3(1.2f, 0f, 2.3f);
            actorGo.AddComponent<ActorNavigator>();
            var shot = library.CreateShot(SceneCaptureMode.Current, "KeepState");

            var env = StudioEnvironment.Instance
                ?? _h.Track(new GameObject("[StudioEnv_Test]")).AddComponent<StudioEnvironment>();
            var dockRoot = _h.Track(new GameObject("DockRoot", typeof(RectTransform))).GetComponent<RectTransform>();
            var dock = DirectorDockPanel.Create(dockRoot);
            var palm = PalmMenuUiFactory.Build(_h.Track(new GameObject("Palm")).transform);
            dock.OpenTab(0);
            yield return null;

            var changedEvents = new List<string>();
            void OnThemeChanged(StudioThemeDefinition t) { if (t != null) changedEvents.Add(t.Id); }
            StudioEnvironment.Changed += OnThemeChanged;
            try
            {
                var sw = new Stopwatch();
                string[] seq = { "daylight", "forge", "command", "daylight" };
                foreach (string id in seq)
                {
                    sw.Restart();
                    env.Apply(id);
                    yield return null;
                    sw.Stop();
                    Assert.Less(sw.Elapsed.TotalMilliseconds, 500.0, $"Theme switch {id} exceeded budget");
                    Assert.AreEqual(id, env.Current.Id);
                    Assert.AreEqual(env.Current.IsDark, SpatialUiKit.IsDark);
                    Assert.AreEqual(1, CountActiveThemeRoots(env.transform), "Old studio theme root leaked");
                }
                CollectionAssert.AreEqual(seq, changedEvents);
            }
            finally
            {
                StudioEnvironment.Changed -= OnThemeChanged;
            }

            Assert.AreEqual(1, library.Count);
            Assert.AreEqual(shot.shotId, library.Shots[0].shotId);
            Assert.Less(Vector3.Distance(new Vector3(1.2f, 0f, 2.3f), actorGo.transform.position), 0.001f);
            Assert.IsTrue(palm.IsValid);
            Assert.AreEqual(0, dock.GetComponentsInChildren<Text>(true).Length);
        }

        [UnityTest]
        public IEnumerator CaptureIsolation_AndCutawaySeparation_ZeroStudioOrObserverLeakage()
        {
            var observerCam = _h.CreateMainCamera("ObserverMainCam");
            observerCam.transform.position = new Vector3(0f, 1.4f, -3.5f);
            observerCam.transform.LookAt(Vector3.zero);
            _h.CreateEventSystemWithXRUI();

            var tabletop = _h.Track(new GameObject("Tabletop")).AddComponent<TabletopDirector>();
            tabletop.currentMode = TabletopDirector.ScaleMode.TabletopMini;

            var stageRoot = _h.Track(new GameObject("Miniature"));
            var frontWall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            frontWall.name = "FrontCutawayWall";
            frontWall.transform.SetParent(stageRoot.transform, false);
            frontWall.transform.position = new Vector3(0f, 1.2f, -1.5f);
            frontWall.transform.localScale = new Vector3(4f, 2.4f, 0.2f);
            var frontRenderer = frontWall.GetComponent<Renderer>();
            var frontCollider = frontWall.GetComponent<Collider>();

            var env = StudioEnvironment.Instance
                ?? _h.Track(new GameObject("[StudioEnv_Test]")).AddComponent<StudioEnvironment>();
            env.Apply("daylight");

            var cutaway = DirectorCutaway.Instance
                ?? _h.Track(new GameObject("[Cutaway_Test]")).AddComponent<DirectorCutaway>();
            cutaway.ObserverCutaway = true;
            cutaway.ObserverOverride = observerCam.transform;
            cutaway.Rebuild();

            var shotCam = _h.Track(new GameObject("DirectorShotCam")).AddComponent<Camera>();
            shotCam.enabled = false;
            shotCam.transform.position = new Vector3(0f, 1.2f, 1.0f);
            shotCam.transform.LookAt(frontWall.transform.position);
            var uiCanvas = _h.CreateWorldCanvas("TestUiOverlay");
            yield return null;

            bool observerSawHidden = false;
            bool shotSawFullWall = false;
            bool studioSuppressedInCapture = false;
            void InspectCamera(ScriptableRenderContext ctx, Camera cam)
            {
                if (cam == observerCam) observerSawHidden = !frontRenderer.enabled;
                if (cam == shotCam)
                {
                    shotSawFullWall = frontRenderer.enabled;
                    studioSuppressedInCapture = !HasAnyActiveThemeRoot(env.transform);
                }
            }

            RenderPipelineManager.beginCameraRendering += InspectCamera;
            try
            {
                observerSawHidden = false;
                observerCam.Render();
                Assert.IsTrue(observerSawHidden, "Observer must hide front wall in TabletopMini");
                byte[] shotPng = FrameExportUtility.RenderCameraToPng(shotCam, 256, 144, preserveClear: true);
                Assert.Greater(shotPng.Length, 100);
                Assert.IsTrue(shotSawFullWall, "Formal ShotCamera must keep full wall (zero Observer leak)");
                Assert.IsTrue(studioSuppressedInCapture, "Studio theme root must be suppressed during capture");
                Assert.IsTrue(frontCollider.enabled && frontWall.activeSelf, "Physical collider/activeSelf untouched");
                Assert.IsTrue(uiCanvas.enabled, "CaptureVisibilityGuard must restore UI canvas after capture");

                var leakEvents = new List<bool>();
                void OnLeak(bool leak) => leakEvents.Add(leak);
                cutaway.ShotCutawayLeakChanged += OnLeak;
                try
                {
                    cutaway.SetShotVisibility("FrontCutawayWall", false);
                    FrameExportUtility.RenderCameraToPng(shotCam, 256, 144, preserveClear: true);
                    Assert.IsTrue(cutaway.HasShotCutawayLeak, "Shot override hiding frustum wall must flag leak");
                    CollectionAssert.Contains(leakEvents, true);
                    cutaway.ClearShotVisibility();
                }
                finally { cutaway.ShotCutawayLeakChanged -= OnLeak; }

                tabletop.SwitchMode(TabletopDirector.ScaleMode.Immersive1to1);
                yield return null;
                observerSawHidden = false;
                observerCam.Render();
                Assert.IsFalse(HasAnyActiveThemeRoot(env.transform), "Immersive1to1 must hide Studio theme root");
                Assert.IsFalse(observerSawHidden, "Immersive1to1 must restore full walls for Observer");
            }
            finally
            {
                RenderPipelineManager.beginCameraRendering -= InspectCamera;
            }
        }
    }
}
