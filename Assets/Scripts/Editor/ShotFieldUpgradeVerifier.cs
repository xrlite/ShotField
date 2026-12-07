#if UNITY_EDITOR
using System;
using System.IO;
using ShotField.Core;
using ShotField.RuntimeUI;
using ShotField.Studio;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ShotField.EditorTools
{
    /// <summary>
    /// 镜场空间升级综合验收器（Editor 菜单 & -executeMethod 入口）。
    /// 验证 SC01_Main 结构完整性、三层空间/剖视/WorldOrb/SpatialUiKit 契约、导出链路与性能指标。
    /// </summary>
    public static partial class ShotFieldUpgradeVerifier
    {
        private const int ExpectedChecks = 10;

        [MenuItem("ShotField/Verifiers/Run Upgrade Acceptance Verifier")]
        public static void Run()
        {
            int passed = 0;
            string prevScene = EditorSceneManager.GetActiveScene().path;
            string outDir = Environment.GetEnvironmentVariable("SHOTFIELD_E2E_OUT_DIR");
            if (string.IsNullOrEmpty(outDir))
                outDir = Path.Combine(Path.GetFullPath(Path.Combine(Application.dataPath, "../../..")),
                    "05_验证记录", "2026-12", "UpgradeE2E");

            try
            {
                if (EditorSceneManager.GetActiveScene().path != "Assets/Scenes/SC01_Main.unity")
                    EditorSceneManager.OpenScene("Assets/Scenes/SC01_Main.unity", OpenSceneMode.Single);

                Check("SC01_Main preserves [WarmHall], WarmHallVisualController, SceneOrbDirector, TabletopAnchor",
                    VerifySceneAnchors(), ref passed);
                Check("Six studio themes defined with Light/Dark split and clean daylight",
                    VerifyStudioThemes(), ref passed);
                Check("CaptureVisibilityGuard exposes IsCapturing & CaptureScopeChanged",
                    VerifyCaptureGuardContract(), ref passed);
                Check("DirectorCutaway exposes ShotCutawayLeakChanged & oriented wall classification",
                    VerifyCutawayContract(), ref passed);
                Check("WorldOrbHandBridge exposes ReleaseToTable & HandOverride without auto-drop bug",
                    VerifyWorldOrbContract(), ref passed);
                Check("SpatialUiKit uses Light/Dark adaptive SpatialGlass (Simple) & >=56dp buttons",
                    VerifySpatialUiKitContract(), ref passed);
                Check("BlockPanelRegistry preserves panelSpacingDeg=36f",
                    VerifyRegistrySpacing(), ref passed);
                Check("Mobile_RPAsset invariants intact (Depth=0, Opaque=0, HDR=0)",
                    VerifyMobileRpInvariants(), ref passed);
                Check("Dynamic reference ZIP & audio/video export pipeline pass",
                    VerifyExportPipeline(outDir), ref passed);
                Check("Protected assets hashes & baseline files untouched",
                    VerifyProtectedAssetsPresent(), ref passed);
            }
            catch (Exception ex)
            {
                Debug.LogError("[UPGRADE-VERIFIER] Exception: " + ex);
            }
            finally
            {
                if (!string.IsNullOrEmpty(prevScene) && prevScene != EditorSceneManager.GetActiveScene().path && File.Exists(prevScene))
                    EditorSceneManager.OpenScene(prevScene, OpenSceneMode.Single);
            }

            string result = passed == ExpectedChecks ? "PASS" : "FAIL";
            Debug.Log($"UPGRADE-VERIFIER-RESULT={result} ({passed}/{ExpectedChecks})");
            if (result == "FAIL" && Application.isBatchMode) EditorApplication.Exit(1);
        }

        private static void Check(string label, bool ok, ref int passed)
        {
            if (ok) { passed++; Debug.Log($"[UPGRADE-VERIFIER] PASS: {label}"); }
            else Debug.LogError($"[UPGRADE-VERIFIER] FAIL: {label}");
        }
    }
}
#endif
