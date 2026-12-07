using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using ShotField.Core;
using ShotField.RuntimeUI;
using ShotField.Studio;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShotField.Tests.EditMode
{
    [TestFixture]
    public sealed partial class StudioUpgradeTests
    {
        private readonly List<Object> _created = new List<Object>();
        private AmbientMode _savedAmbientMode;
        private Color _savedAmbientLight;
        private float _savedAmbientIntensity;

        [SetUp]
        public void SetUp()
        {
            _savedAmbientMode = RenderSettings.ambientMode;
            _savedAmbientLight = RenderSettings.ambientLight;
            _savedAmbientIntensity = RenderSettings.ambientIntensity;
        }

        [TearDown]
        public void TearDown()
        {
            RenderSettings.ambientMode = _savedAmbientMode;
            RenderSettings.ambientLight = _savedAmbientLight;
            RenderSettings.ambientIntensity = _savedAmbientIntensity;
            SpatialUiKit.ApplyMode(true);
            E2ETestHelpers.DestroyAllTracked(_created);
        }

        [Test]
        public void StudioThemes_DefineSixThemes_WithLightDarkSplitAndCleanDaylight()
        {
            Assert.AreEqual(6, StudioThemeDefinition.All.Length);
            Assert.IsFalse(StudioThemeDefinition.Get("daylight").IsDark);
            Assert.IsFalse(StudioThemeDefinition.Get("dune").IsDark);
            Assert.IsFalse(StudioThemeDefinition.Get("grove").IsDark);
            Assert.IsTrue(StudioThemeDefinition.Get("forge").IsDark);
            Assert.IsTrue(StudioThemeDefinition.Get("command").IsDark);
            Assert.IsTrue(StudioThemeDefinition.Get("horizon").IsDark);

            var daylight = StudioThemeDefinition.Get("daylight");
            Assert.Greater(daylight.Wall.r, 0.90f);
            Assert.Greater(daylight.Wall.g, 0.90f);
            Assert.Greater(daylight.Wall.b, 0.90f);
            Assert.Greater(daylight.SkyTint.b, daylight.SkyTint.r,
                "Daylight sky must be cool crisp blue-grey, never muddy brown");
        }

        [Test]
        public void CaptureVisibilityGuard_RefCountsAndEmitsCaptureScopeChanged()
        {
            var events = new List<bool>();
            void Handler(bool active) => events.Add(active);
            CaptureVisibilityGuard.CaptureScopeChanged += Handler;

            var camGo = new GameObject("CaptureScopeProbe");
            _created.Add(camGo);
            var cam = camGo.AddComponent<Camera>();
            int initialMask = cam.cullingMask;

            try
            {
                Assert.IsFalse(CaptureVisibilityGuard.IsCapturing);
                using (CaptureVisibilityGuard.Begin(cam))
                {
                    Assert.IsTrue(CaptureVisibilityGuard.IsCapturing);
                    using (CaptureVisibilityGuard.Begin(cam))
                    {
                        Assert.IsTrue(CaptureVisibilityGuard.IsCapturing);
                    }
                    Assert.IsTrue(CaptureVisibilityGuard.IsCapturing,
                        "Nested capture scope must stay active until outer scope disposes");
                }
                Assert.IsFalse(CaptureVisibilityGuard.IsCapturing);
                Assert.AreEqual(initialMask, cam.cullingMask);
                CollectionAssert.AreEqual(new[] { true, false }, events);
            }
            finally
            {
                CaptureVisibilityGuard.CaptureScopeChanged -= Handler;
            }
        }

        [Test]
        public void FirstScreenBrandMoment_RestoresAmbientOnDismissImmediate_AndGuardsLegacyPxr()
        {
            var camGo = new GameObject("BrandProbeCam");
            _created.Add(camGo);
            camGo.tag = "MainCamera";
            camGo.AddComponent<Camera>();

            var targetAmbient = new Color(0.25f, 0.30f, 0.35f, 1f);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = targetAmbient;
            RenderSettings.ambientIntensity = 1.25f;

            var momentGo = new GameObject("BrandMomentProbe");
            _created.Add(momentGo);
            var moment = momentGo.AddComponent<FirstScreenBrandMoment>();
            moment.CaptureAt(0.5f);
            moment.DismissImmediate();

            Assert.AreEqual(AmbientMode.Flat, RenderSettings.ambientMode);
            Assert.AreEqual(targetAmbient.r, RenderSettings.ambientLight.r, 0.005f);
            Assert.AreEqual(targetAmbient.g, RenderSettings.ambientLight.g, 0.005f);
            Assert.AreEqual(targetAmbient.b, RenderSettings.ambientLight.b, 0.005f);
            Assert.AreEqual(1.25f, RenderSettings.ambientIntensity, 0.005f);

            string brandSrc = E2ETestHelpers.ReadProjectText("Assets/Scripts/RuntimeUI/FirstScreenBrandMoment.cs");
            Assert.IsFalse(Regex.IsMatch(brandSrc, @"^\s*using\s+ByteDance\.PICO\.XR\s*;", RegexOptions.Multiline)
                && !brandSrc.Contains("#if !ENABLE_PICO_OPENXR_SDK"),
                "FirstScreenBrandMoment must guard ByteDance.PICO.XR under #if !ENABLE_PICO_OPENXR_SDK");
        }

        [Test]
        public void TabletopDirector_ScaleModeChanged_FiresOnTransitions_AndMobileRpAssetIntact()
        {
            var root = new GameObject("ScaleModeProbe");
            _created.Add(root);
            var dir = root.AddComponent<TabletopDirector>();
            var events = new List<TabletopDirector.ScaleMode>();
            void OnChanged(TabletopDirector.ScaleMode mode) => events.Add(mode);
            TabletopDirector.ScaleModeChanged += OnChanged;

            try
            {
                dir.SwitchMode(TabletopDirector.ScaleMode.Immersive1to1);
                dir.SwitchMode(TabletopDirector.ScaleMode.TabletopMini);
                CollectionAssert.AreEqual(
                    new[] { TabletopDirector.ScaleMode.Immersive1to1, TabletopDirector.ScaleMode.TabletopMini },
                    events);
            }
            finally
            {
                TabletopDirector.ScaleModeChanged -= OnChanged;
            }

            string rpYaml = E2ETestHelpers.ReadProjectText("Assets/Settings/Mobile_RPAsset.asset");
            Assert.AreEqual("0", E2ETestHelpers.ExtractYamlValue(rpYaml, "m_RequireDepthTexture"));
            Assert.AreEqual("0", E2ETestHelpers.ExtractYamlValue(rpYaml, "m_RequireOpaqueTexture"));
            Assert.AreEqual("0", E2ETestHelpers.ExtractYamlValue(rpYaml, "m_SupportsHDR"));
        }
    }
}
