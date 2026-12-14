using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using ShotField.Core;
using ShotField.RuntimeUI;
using UnityEngine;

namespace ShotField.Tests.EditMode
{
    [TestFixture]
    public class Tier1_Gate1VisualTests
    {
        private readonly List<Object> _created = new List<Object>();

        [TearDown]
        public void TearDown() => E2ETestHelpers.DestroyAllTracked(_created);

        [Test]
        public void F11_SC01Main_HasSingleWarmHallRootWithVisualAndOrbControllers()
        {
            string scene = E2ETestHelpers.ReadProjectText("Assets/Scenes/SC01_Main.unity");
            Assert.AreEqual(1, Regex.Matches(scene, Regex.Escape("m_Name: '[WarmHall]'")).Count,
                "F1.1: SC01_Main must keep exactly one authoritative WarmHall root");

            string visualMeta = E2ETestHelpers.ReadProjectText("Assets/Scripts/RuntimeUI/WarmHallVisualController.cs.meta");
            string orbMeta = E2ETestHelpers.ReadProjectText("Assets/Scripts/RuntimeUI/SceneOrbDirector.cs.meta");
            StringAssert.Contains(E2ETestHelpers.ExtractYamlValue(visualMeta, "guid"), scene,
                "F1.1: WarmHall root must reference WarmHallVisualController");
            StringAssert.Contains(E2ETestHelpers.ExtractYamlValue(orbMeta, "guid"), scene,
                "F1.1: WarmHall root must reference SceneOrbDirector");
        }

        [Test]
        public void F11_HallArtBuilder_UsesTargetArchGoldHexC9A861()
        {
            string builderSrc = E2ETestHelpers.ReadProjectText("Assets/Scripts/Editor/HallArt/HallArtBuilder.cs");
            bool hasGold = builderSrc.IndexOf("C9A861", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                           Regex.IsMatch(builderSrc, @"0\.788f?.*0\.659f?.*0\.380f?");
            Assert.IsTrue(hasGold, "F1.1: Inner arch gold must match #C9A861");
            StringAssert.DoesNotContain("new GameObject(\"GlassMonitor\")", builderSrc,
                "F1.4: Builder must not recreate the legacy 3D monitor");
        }

        [Test]
        public void F12_TripoConfig_LoadsSafeDefaultsAndResourcesTemplateHasZeroKeys()
        {
            TripoConfig cfg = TripoConfig.Load();
            Assert.IsNotNull(cfg);
            StringAssert.Contains("tripo3d.ai", cfg.Endpoint);
            Assert.Greater(cfg.FaceLimit, 0);
            Assert.IsNotEmpty(cfg.TextToModelVersion);

            string resJson = E2ETestHelpers.ReadProjectText("Assets/Resources/ai_config.local.json");
            Assert.AreEqual(2, E2ETestHelpers.CountMatches(resJson, "\"apiKey\"\\s*:\\s*\"\""),
                "F1.2/F3.3: Assets/Resources/ai_config.local.json must have empty apiKey fields");
        }

        [Test]
        public void F12_ThreeTripoHeroGlbAssets_ExistUnderAssetsModels()
        {
            string modelsDir = E2ETestHelpers.AssetFullPath("Assets/Models");
            Assert.IsTrue(Directory.Exists(modelsDir), "Assets/Models directory must exist");
            string[] glbs = Directory.GetFiles(modelsDir, "*.glb", SearchOption.AllDirectories);
            Assert.GreaterOrEqual(glbs.Length, 3,
                "F1.2: At least 3 Tripo hero GLB assets (tabletop, camera/steadicam, living-room set) must exist");
        }

        [Test]
        public void F13_TripoMaskMapConversion_And_OfflineLightmapDataExist()
        {
            var roughness = new Texture2D(2, 1, TextureFormat.RGBA32, false, true);
            _created.Add(roughness);
            roughness.SetPixels32(new[]
            {
                new Color32(10, 64, 200, 255), new Color32(20, 192, 100, 255)
            });
            roughness.Apply();
            var mask = UrpMaskMapUtility.BuildMaskMap(roughness, "MaskMap_Test");
            _created.Add(mask);
            var pixels = mask.GetPixels32();
            Assert.AreEqual(200, pixels[0].r, "F1.3: glTF B channel must become URP metallic R");
            Assert.AreEqual(255, pixels[0].g, "F1.3: occlusion defaults to opaque");
            Assert.AreEqual(0, pixels[0].b, "F1.3: detail mask defaults to zero");
            Assert.AreEqual(191, pixels[0].a, "F1.3: roughness G must invert to smoothness A");
            Assert.AreEqual(63, pixels[1].a, "F1.3: high roughness must become low smoothness");

            string lightData = E2ETestHelpers.AssetFullPath("Assets/Scenes/SC01_Main/LightingData.asset");
            Assert.IsTrue(File.Exists(lightData), "F1.3: Offline Lightmapper LightingData.asset must exist");
        }

        [Test]
        public void F14_SpatialGlassShader_DefinesRequiredRoundedBorderAndHighlightProperties()
        {
            string shaderSrc = E2ETestHelpers.ReadProjectText("Assets/Shaders/SpatialGlass.shader");
            StringAssert.Contains("_BaseColor", shaderSrc);
            StringAssert.Contains("_CornerRadius", shaderSrc);
            StringAssert.Contains("_BorderWidth", shaderSrc);
            StringAssert.Contains("_HighlightColor", shaderSrc);
            StringAssert.Contains("_RectSize", shaderSrc);
        }

        [Test]
        public void F14_SpatialGlassMaterialAndApi_PreserveWarmDefaultsAndInstanceOverrides()
        {
            var source = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/SP01/Resources/UI/SpatialGlass.mat");
            Assert.IsNotNull(source, "SpatialGlass.mat must exist");
            Assert.AreEqual(32f, source.GetFloat("_CornerRadius"), 0.01f,
                "F1.4: 32px is the shared source default; roles override per instance");
            Color warm = source.GetColor("_BaseColor");
            Assert.Greater(warm.r, 0.9f);
            Assert.Greater(warm.g, 0.9f);
            Assert.AreEqual(0.68f, warm.a, 0.01f, "F1.4: source alpha stays 0.68 to avoid changing legacy callers");

            var go = new GameObject("SpatialGlass_Test", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            _created.Add(go);
            var image = go.GetComponent<UnityEngine.UI.Image>();
            var requested = new Color(0.96f, 0.93f, 0.86f, 0.94f);
            var instance = SpatialGlass.Apply(image, requested, 20f);
            _created.Add(instance);
            Assert.IsNotNull(instance, "F1.4: SpatialGlass.Apply must create an instance material");
            Assert.AreEqual(requested.r, instance.GetColor("_BaseColor").r, 0.001f);
            Assert.AreEqual(requested.a, instance.GetColor("_BaseColor").a, 0.001f);
            Assert.AreEqual(20f, instance.GetFloat("_CornerRadius"), 0.001f);
            Assert.AreSame(instance, image.material);
            Assert.IsNotNull(go.GetComponent<SpatialGlassBinder>());
        }

        [Test]
        public void F14_Zero3DCubeGlassMonitorInHallAndScene_And_SpatialGlassStyleExists()
        {
            string hallPrefab = E2ETestHelpers.ReadProjectText("Assets/Prefabs/Stages/HallArt.prefab");
            Assert.IsFalse(hallPrefab.Contains("m_Name: GlassMonitor"),
                "F1.4: Legacy 3D cube GlassMonitor must be removed from HallArt.prefab");

            var applyMethod = typeof(SpatialGlass).GetMethod("Apply",
                BindingFlags.Public | BindingFlags.Static, null,
                new[] { typeof(UnityEngine.UI.Image), typeof(Color), typeof(float) }, null);
            Assert.IsNotNull(applyMethod, "F1.4: SpatialGlass.Apply(Image, Color, radius) must exist");
        }
    }
}