using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using ShotField.RuntimeUI;
using ShotField.Studio;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ShotField.Tests.EditMode
{
    public sealed partial class StudioUpgradeTests
    {
        [Test]
        public void SpatialUiKit_LightDarkTokens_TouchTargets_AndSetSurfaceColor()
        {
            Assert.GreaterOrEqual(SpatialUiKit.MinTouchHeight, 56f);

            var canvasGo = new GameObject("UiKitCanvas", typeof(RectTransform), typeof(Canvas));
            _created.Add(canvasGo);
            var parent = canvasGo.transform;

            SpatialUiKit.ApplyMode(false);
            Assert.IsFalse(SpatialUiKit.IsDark);
            // 本用例验证的是 SpatialGlass（SDF 玻璃）壳：必须走 useGlass 路径才有
            // Image.Type.Simple + sprite 清空 + SpatialGlassBinder，漏传 useGlass 会落到九宫格 Rounded 分支。
            var surface = SpatialUiKit.Surface(parent, "GlassWin", Vector2.zero,
                new Vector2(600f, 360f), 32, SpatialUiKit.Window, border: true, shadow: false, useGlass: true);
            var img = surface.GetComponent<Image>();
            Assert.IsNotNull(img);
            Assert.AreEqual(Image.Type.Simple, img.type, "SpatialGlass shell must use Image.Type.Simple");
            Assert.IsNull(img.sprite, "SpatialGlass shell must clear sprite so 0..1 UVs match SDF corners");
            Assert.IsNotNull(surface.GetComponent<SpatialGlassBinder>());

            // SpatialUiKit.IsDark 默认 true（见 SpatialUiKit.Theme.cs:19），本用例要覆盖
            // 「浅色起点 -> 切深色」这条路径，必须先显式落回浅色，否则首条断言测的是深色 token。
            SpatialUiKit.ApplyMode(false);
            Assert.IsFalse(SpatialUiKit.IsDark, "Precondition: light mode must be the starting point");

            var label = RuntimeUiFactory.CreateTmpLabel(surface.transform, "Title", "标题",
                (int)SpatialUiKit.Title, Vector2.zero, new Vector2(300f, 44f), SpatialUiKit.TextPrimary);
            Assert.Less(label.color.r, 0.35f, "Light mode primary text must stay dark for contrast");

            var btn = SpatialUiKit.Button(surface.transform, "Cta", "确定", Vector2.zero,
                new Vector2(140f, 40f), SpatialUiKit.Emphasis.Primary);
            Assert.GreaterOrEqual(((RectTransform)btn.transform).sizeDelta.y, 56f,
                "Interactive buttons must meet 56dp minimum touch height");

            SpatialUiKit.ApplyMode(true);
            Assert.IsTrue(SpatialUiKit.IsDark);
            Assert.Greater(label.color.r, 0.85f, "Dark mode must flip text contrast on glass panels");

            var custom = new Color(0.25f, 0.50f, 0.75f, 0.90f);
            SpatialUiKit.SetSurfaceColor(img, custom);
            Assert.AreEqual(Color.white, img.color, "Glass image tint must remain Color.white");
            // SetSurfaceColor 走 SpatialGlassBinder 路径（见 SpatialUiKit.cs:113-129），
            // 写入的是 binder 持有的基色，不回写 Image.color；读取必须用配套的 GetSurfaceColor。
            Assert.AreEqual(custom.b, SpatialUiKit.GetSurfaceColor(img).b, 0.01f,
                "Glass base color must round-trip through binder");
        }

        [Test]
        public void SpatialUiKit_RegistrySpacing36_AndNoMuddyBrownHoldouts()
        {
            var host = new GameObject("RegistryProbe");
            _created.Add(host);
            var reg = host.AddComponent<BlockPanelRegistry>();
            Assert.AreEqual(36f, reg.panelSpacingDeg, 0.01f,
                "BlockPanelRegistry.panelSpacingDeg must remain 36f for ThreeCardWorkspaceVerifier");

            string[] checkedFiles =
            {
                "Assets/Scripts/RuntimeUI/Blocks/TimelineCardView.cs",
                "Assets/Scripts/RuntimeUI/Blocks/TimelineCardView.Tracks.cs",
                "Assets/Scripts/RuntimeUI/Blocks/AssetDrawerCardView.cs",
                "Assets/Scripts/RuntimeUI/Blocks/StageDrawerSection.cs",
                "Assets/Scripts/RuntimeUI/Blocks/MonitorCardReviewWall.cs",
                "Assets/Scripts/RuntimeUI/VrCommunityPanel.cs"
            };
            string[] forbiddenPatterns =
            {
                @"74\s*,\s*58\s*,\s*40",
                @"74\s*,\s*60\s*,\s*42",
                @"0\.23f\s*,\s*0\.19f\s*,\s*0\.13f",
                @"#342F29|#201D19|#2E2A25",
                @"0\.105f\s*,\s*0\.088f\s*,\s*0\.062f",
                @"0\.075f\s*,\s*0\.062f\s*,\s*0\.045f"
            };
            foreach (var rel in checkedFiles)
            {
                string src = E2ETestHelpers.ReadProjectText(rel);
                foreach (var pattern in forbiddenPatterns)
                {
                    Assert.IsFalse(Regex.IsMatch(src, pattern, RegexOptions.IgnoreCase),
                        $"Muddy brown color literal ({pattern}) still present in {rel}");
                }
            }
        }

        [Test]
        public void DirectorCutaway_ClassifiesRotatedWall_PreservesPhysics_AndExposesShotOverrides()
        {
            var stageRoot = new GameObject("Miniature");
            _created.Add(stageRoot);
            var wallGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wallGo.name = "AngledFrontWall";
            wallGo.transform.SetParent(stageRoot.transform, false);
            wallGo.transform.position = new Vector3(0f, 1.25f, -2f);
            wallGo.transform.rotation = Quaternion.Euler(0f, 45f, 0f);
            wallGo.transform.localScale = new Vector3(4f, 2.5f, 0.2f);
            var collider = wallGo.GetComponent<Collider>();
            Assert.IsTrue(collider.enabled);

            var cutawayGo = new GameObject("CutawayProbe");
            _created.Add(cutawayGo);
            var cutaway = cutawayGo.AddComponent<DirectorCutaway>();
            cutaway.Rebuild();

            Assert.GreaterOrEqual(cutaway.WallCount, 1, "Rotated thin tall wall must be detected");
            Assert.IsTrue(collider.enabled, "Cutaway must never disable physical colliders");
            Assert.IsTrue(wallGo.activeSelf, "Cutaway must never call SetActive(false) on walls");

            cutaway.SetShotVisibility("AngledFrontWall", false);
            Assert.IsTrue(cutaway.IsShotOverridden("AngledFrontWall"));
            cutaway.ClearShotVisibility();
            Assert.IsFalse(cutaway.IsShotOverridden("AngledFrontWall"));
            Assert.IsFalse(cutaway.HasShotCutawayLeak);
        }

        [Test]
        public void WorldOrbHandBridge_ContractExists_AndExposesReleaseToTable()
        {
            var bridgeGo = new GameObject("WorldOrbBridgeProbe");
            _created.Add(bridgeGo);
            var bridge = bridgeGo.AddComponent<WorldOrbHandBridge>();
            Assert.Greater(bridge.SnapRadius, 0.1f);
            Assert.AreEqual("idle", bridge.State);
            Assert.IsNotNull(typeof(WorldOrbHandBridge).GetMethod("ReleaseToTable"),
                "WorldOrbHandBridge must expose ReleaseToTable() for intentional drop gating");
        }
    }
}
