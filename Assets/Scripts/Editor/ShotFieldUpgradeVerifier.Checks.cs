#if UNITY_EDITOR
using System;
using System.IO;
using ShotField.Core;
using ShotField.Export;
using ShotField.RuntimeUI;
using ShotField.Studio;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace ShotField.EditorTools
{
    public static partial class ShotFieldUpgradeVerifier
    {
        private static bool VerifySceneAnchors()
        {
            var hall = GameObject.Find("[WarmHall]");
            var visual = UnityEngine.Object.FindAnyObjectByType<WarmHallVisualController>(FindObjectsInactive.Include);
            var orbDir = UnityEngine.Object.FindAnyObjectByType<SceneOrbDirector>(FindObjectsInactive.Include);
            var tabletop = UnityEngine.Object.FindAnyObjectByType<TabletopDirector>(FindObjectsInactive.Include);
            return hall != null && visual != null && orbDir != null && tabletop != null && tabletop.TabletopAnchor != null;
        }

        private static bool VerifyStudioThemes()
        {
            if (StudioThemeDefinition.All == null || StudioThemeDefinition.All.Length != 6) return false;
            var day = StudioThemeDefinition.Get("daylight");
            var forge = StudioThemeDefinition.Get("forge");
            var cmd = StudioThemeDefinition.Get("command");
            return day != null && !day.IsDark && forge != null && forge.IsDark && cmd != null && cmd.IsDark
                && day.Wall.r > 0.9f && day.SkyTint.b > day.SkyTint.r;
        }

        private static bool VerifyCaptureGuardContract()
        {
            bool entered = false;
            bool exited = false;
            void Handler(bool v) { if (v) entered = true; else exited = true; }
            CaptureVisibilityGuard.CaptureScopeChanged += Handler;
            try
            {
                using (CaptureVisibilityGuard.Begin(null))
                {
                    if (!CaptureVisibilityGuard.IsCapturing) return false;
                }
                return entered && exited && !CaptureVisibilityGuard.IsCapturing;
            }
            finally { CaptureVisibilityGuard.CaptureScopeChanged -= Handler; }
        }

        private static bool VerifyCutawayContract()
        {
            var t = typeof(DirectorCutaway);
            return t.GetProperty("HasShotCutawayLeak") != null
                && t.GetProperty("ShotCutawayLeakReason") != null
                && t.GetEvent("ShotCutawayLeakChanged") != null
                && t.GetMethod("SetShotVisibility") != null
                && t.GetMethod("ClearShotVisibility") != null;
        }

        private static bool VerifyWorldOrbContract()
        {
            var t = typeof(WorldOrbHandBridge);
            return t.GetField("HandOverride") != null && t.GetMethod("ReleaseToTable") != null;
        }

        private static bool VerifySpatialUiKitContract()
        {
            bool savedDark = SpatialUiKit.IsDark;
            var go = new GameObject("VerifierUiRoot", typeof(RectTransform), typeof(Canvas));
            try
            {
                SpatialUiKit.ApplyMode(false);
                var surf = SpatialUiKit.Surface(go.transform, "GlassProbe", Vector2.zero,
                    new Vector2(400f, 240f), 32, SpatialUiKit.Window, border: true, shadow: false);
                var img = surf.GetComponent<Image>();
                var btn = SpatialUiKit.Button(surf.transform, "Btn", "确认", Vector2.zero,
                    new Vector2(120f, 40f), SpatialUiKit.Emphasis.Primary);
                SpatialUiKit.SetSurfaceColor(img, SpatialUiKit.Card);
                bool ok = img.type == Image.Type.Simple && img.sprite == null
                    && surf.GetComponent<SpatialGlassBinder>() != null
                    && ((RectTransform)btn.transform).sizeDelta.y >= 56f
                    && img.color == Color.white;
                return ok;
            }
            finally
            {
                SpatialUiKit.ApplyMode(savedDark);
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        private static bool VerifyRegistrySpacing()
        {
            var go = new GameObject("VerifierReg");
            try
            {
                var reg = go.AddComponent<BlockPanelRegistry>();
                return Mathf.Abs(reg.panelSpacingDeg - 36f) < 0.01f;
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }

        private static bool VerifyMobileRpInvariants()
        {
            string path = Path.GetFullPath("Assets/Settings/Mobile_RPAsset.asset");
            if (!File.Exists(path)) return false;
            string yaml = File.ReadAllText(path);
            return yaml.Contains("m_RequireDepthTexture: 0")
                && yaml.Contains("m_RequireOpaqueTexture: 0")
                && yaml.Contains("m_SupportsHDR: 0");
        }

        private static bool VerifyExportPipeline(string outDir)
        {
            Directory.CreateDirectory(outDir);
            string zipPath = Path.Combine(outDir, "verifier_dynamic.zip");
            try
            {
                var shot = new ShotData
                {
                    shotId = "SC01-VER",
                    revision = 1,
                    intent = "Upgrade verifier dynamic check",
                    camera = new ShotCameraState { position = new Vector3(1f, 1.2f, 1f), aspect = ShotCameraState.DefaultAspect }
                };
                shot.trajectory = CameraMotionPresets.CreatePreset(CameraMotionType.DollyPush, Vector3.zero, 1.5f);
                var f1 = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x01 };
                var f2 = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x02 };
                ShotPackageDynamicExporter.ExportDynamicPackageToFile(shot, new[] { f1, f2 }, zipPath, 12);
                bool zipOk = ShotPackageDynamicExporter.VerifyDynamicZipPackage(zipPath, out int frames, out _) && frames == 2;
                float[] audio = TimelineAudioRenderer.RenderStereo48k(0.25f, null);
                bool audioOk = audio != null && audio.Length > 0;
                bool platOk = VideoExportSession.PlatformSupported(out _) || Application.platform != RuntimePlatform.WindowsEditor;
                return zipOk && audioOk && platOk;
            }
            finally
            {
                if (File.Exists(zipPath)) File.Delete(zipPath);
            }
        }

        private static bool VerifyProtectedAssetsPresent()
        {
            return File.Exists(Path.GetFullPath("Assets/Settings/DefaultVolumeProfile.asset"))
                && File.Exists(Path.GetFullPath("Assets/Resources/Fonts/ShotFieldSansSC SDF.asset"))
                && File.Exists(Path.GetFullPath("Packages/manifest.json"))
                && File.Exists(Path.GetFullPath("Assets/Scripts/Core/ShotPassportStore.cs"))
                && File.Exists(Path.GetFullPath("Assets/Scripts/Core/ShotData.cs"))
                && File.Exists(Path.GetFullPath("Assets/Resources/PICOProjectSetting.asset"));
        }
    }
}
#endif
