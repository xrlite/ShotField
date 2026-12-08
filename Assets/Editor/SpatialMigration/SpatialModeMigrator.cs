// 镜场 · PICO Spatial 模式迁移器（编辑器侧）
// 目的：用官方等价步骤把工程从 PICO XR(OpenXR) 切到 PICO Spatial。
// 依据：PXR_PortalEditor.applyPICOAppModeSpatialAdapterAction + SpatialAdapterSetup.Setup。
// 只改工程设置与资产，不碰场景、不删文件。
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShotField.SpatialMigration
{
    public static class SpatialModeMigrator
    {
        const string XrSettingsAsset = "Assets/XR/Settings/PXR_Settings.asset";
        const string ProjectSettingAsset = "Assets/Resources/PXR_ProjectSetting.asset";
        const string RuntimeSettingsAsset = "Assets/Settings/SpatialAdapterRuntimeSettings.asset";
        const string AdapterPackage = "com.bytedance.pico.spatialadapter";
        const string DefineSpatial = "PICO_MS_SDK";

        [MenuItem("ShotField/Spatial/1 应用到 PICO Spatial 模式", false, 1)]
        public static void ApplySpatialMode()
        {
            var log = new System.Text.StringBuilder();

            // 1. Build target / player settings（等价于 SpatialAdapterSetup.Setup 的非弹窗部分）
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            {
                EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
            }
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel29;
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.applicationEntry = AndroidApplicationEntry.Activity;
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan });
            PlayerSettings.SplashScreen.show = false;
            log.AppendLine("- 构建设置：Android / IL2CPP / ARM64 / MinSdk29 / Vulkan-only / Splash off");

            // 2. Android Manifest（官方 Setup 的核心动作）
            if (CopyManifests(log) == false)
            {
                Debug.LogError("[Spatial迁移] 未找到 com.bytedance.pico.spatialadapter 包，迁移中止。");
                return;
            }

            // 3. appMode = Spatial（PXR_Settings）
            SetSerializedInt(XrSettingsAsset, "appMode", 1, log, "PXR_Settings.appMode");

            // 4. isSpatialAdapter = true（PXR_ProjectSetting）
            SetSerializedBool(ProjectSettingAsset, "isSpatialAdapter", true, log, "PXR_ProjectSetting.isSpatialAdapter");

            // 5. 脚本宏：加 PICO_MS_SDK
            var defines = PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Android)
                .Split(';').Where(d => !string.IsNullOrEmpty(d)).ToList();
            if (!defines.Contains(DefineSpatial))
            {
                defines.Add(DefineSpatial);
                PlayerSettings.SetScriptingDefineSymbols(NamedBuildTarget.Android, string.Join(";", defines));
                log.AppendLine("- 宏：已加入 " + DefineSpatial);
            }
            else
            {
                log.AppendLine("- 宏：已存在 " + DefineSpatial);
            }

            // 6. SpatialAdapter 运行时设置：IBL 0.35 + 关 Unlit ToneMapping
            ApplyRuntimeSettings(log);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[Spatial迁移] 完成\n" + log);
        }

        [MenuItem("ShotField/Spatial/2 只读体检", false, 2)]
        public static void Inspect()
        {
            var sb = new System.Text.StringBuilder();
            var p = UnityEditor.PackageManager.PackageInfo.FindForPackageName(AdapterPackage);
            sb.AppendLine("包: " + (p == null ? "未安装" : p.version));
            sb.AppendLine("构建目标: " + EditorUserBuildSettings.activeBuildTarget);
            sb.AppendLine("图形API: " + string.Join(",", PlayerSettings.GetGraphicsAPIs(BuildTarget.Android)));
            sb.AppendLine("宏: " + PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Android));
            sb.AppendLine("AndroidManifest: " + File.Exists("Assets/Plugins/Android/AndroidManifest.xml"));
            sb.AppendLine("LauncherManifest: " + File.Exists("Assets/Plugins/Android/LauncherManifest.xml"));
            sb.AppendLine("RuntimeSettings: " + File.Exists(RuntimeSettingsAsset));
            Debug.Log("[Spatial体检]\n" + sb);
        }

        static bool CopyManifests(System.Text.StringBuilder log)
        {
            var pkg = UnityEditor.PackageManager.PackageInfo.FindForPackageName(AdapterPackage);
            if (pkg == null) return false;
            var src = Path.Combine(pkg.resolvedPath, "Manifest");
            var dst = Path.Combine("Assets", "Plugins", "Android");
            if (!Directory.Exists(dst)) Directory.CreateDirectory(dst);
            foreach (var file in Directory.GetFiles(src))
            {
                File.Copy(file, Path.Combine(dst, Path.GetFileName(file)), true);
            }
            log.AppendLine("- Manifest：已复制 AndroidManifest.xml / LauncherManifest.xml");
            return true;
        }

        static void ApplyRuntimeSettings(System.Text.StringBuilder log)
        {
            var asset = AssetDatabase.LoadAssetAtPath<ScriptableObject>(RuntimeSettingsAsset);
            if (asset == null)
            {
                var type = System.Type.GetType(
                    "ByteDance.PICO.SpatialAdapter.Exporter.Editor.SpatialAdapterRuntimeSettings, ByteDance.PICO.SpatialAdapter.Exporter");
                if (type == null)
                {
                    log.AppendLine("- RuntimeSettings：类型未解析，跳过（需先让包自建该资产）");
                    return;
                }
                var dir = Path.GetDirectoryName(RuntimeSettingsAsset);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                asset = ScriptableObject.CreateInstance(type);
                AssetDatabase.CreateAsset(asset, RuntimeSettingsAsset);
            }
            var so = new SerializedObject(asset);
            SetProp(so, "m_enableSpatialAdapter", "bool", true);
            SetProp(so, "m_autoCreateSpatialCamera", "bool", true);
            SetProp(so, "m_disableUnlitTonemapping", "bool", true);
            var ib = so.FindProperty("m_globalImageBasedLightingScale");
            if (ib != null) ib.floatValue = 0.35f;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssetIfDirty(asset);
            log.AppendLine("- RuntimeSettings：自动建空间相机=开 / 关 Unlit ToneMapping / IBL=0.35");
        }

        static void SetProp(SerializedObject so, string name, string kind, object value)
        {
            var p = so.FindProperty(name);
            if (p == null) return;
            if (kind == "bool") p.boolValue = (bool)value;
            else if (kind == "int") p.intValue = (int)value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetSerializedInt(string path, string prop, int value, System.Text.StringBuilder log, string label)
        {
            var obj = AssetDatabase.LoadAssetAtPath<Object>(path);
            if (obj == null) { log.AppendLine("- 缺失：" + path); return; }
            var so = new SerializedObject(obj);
            var p = so.FindProperty(prop);
            if (p == null) { log.AppendLine("- 字段缺失：" + label); return; }
            int before = p.intValue;
            p.intValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(obj);
            AssetDatabase.SaveAssetIfDirty(obj);
            log.AppendLine(string.Format("- {0}：{1} → {2}", label, before, value));
        }

        static void SetSerializedBool(string path, string prop, bool value, System.Text.StringBuilder log, string label)
        {
            var obj = AssetDatabase.LoadAssetAtPath<Object>(path);
            if (obj == null) { log.AppendLine("- 缺失：" + path); return; }
            var so = new SerializedObject(obj);
            var p = so.FindProperty(prop);
            if (p == null) { log.AppendLine("- 字段缺失：" + label); return; }
            bool before = p.boolValue;
            p.boolValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(obj);
            AssetDatabase.SaveAssetIfDirty(obj);
            log.AppendLine(string.Format("- {0}：{1} → {2}", label, before, value));
        }
    }
}
