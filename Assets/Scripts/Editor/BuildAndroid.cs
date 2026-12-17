using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Android 构建入口。只在 Editor 下编译，不会进 Player。
///
/// 变更记录（相对 ShotFieldBuild 时代的 BuildG0.cs）：
/// - 显式设置包名，不再沿用 URP 模板的 com.UnityTechnologies.com.unity.template.urpblank
/// - 显式设置 productName
/// - 主工程路径已改为纯英文，不再需要构建镜像
/// </summary>
public static partial class BuildAndroid
{
    // 主场景唯一入口。以前这里指向白模底稿场景，打出来的包里既没有六色演员也没有轨迹，
    // 属于「装上去第一分钟就穿帮」那类缺陷（全库问题清单 A1）。
    // 2026-12-14：这里还停在 SC01_Main（旧 VR 场景），而工程已经在跑的、EditorBuildSettings 里勾着的
    // 都是 SP01_Studio——按这个入口打出来的包根本不是本轮验收的空间应用。改回与 EditorBuildSettings 同源。
    public const string ScenePath = "Assets/Scenes/SP01_Studio.unity";
    const string PackageId = "com.haoyunlai.shotfield";
    const string ProductName = "镜场 ShotField";
    const string CandidateDir = "Builds/Android";
    const string PicoProjectSettingPath = "Assets/Resources/PICOProjectSetting.asset";
    const int MinCandidateVersionCode = 94;
    // 默认输出到工程内 Build/。需要指定位置时，用环境变量 SHOTFIELD_OUT_APK 覆盖。
    const string OutApk = "Build/ShotField_lab.apk";
    const string OutApkRev1 = "Build/ShotField_rev1_lab.apk";
    const string OutApkD = "Build/ShotField_studioWiring_lab.apk";

    /// <summary>只做构建：IL2CPP + ARM64。PICO SDK 6.2.0 强制要求这两项。</summary>
    public static void BuildIl2Cpp()
    {
        string targetPath = System.Environment.GetEnvironmentVariable("SHOTFIELD_OUT_APK");
        if (string.IsNullOrEmpty(targetPath)) targetPath = OutApkD;
        BuildToPath(targetPath);
    }

    public static void BuildD() => BuildToPath(OutApkD);
    public static void BuildIl2CppRev1() => BuildToPath(OutApkRev1);

    public static void BuildToPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new BuildFailedException("[BuildAndroid] Output path cannot be empty.");

        AssertEyeTrackingSettings();

        string fullPath = Path.GetFullPath(path);
        string normalizedPath = fullPath.Replace('\\', '/');
        string fileName = Path.GetFileName(fullPath);
        bool inCandidateDir = normalizedPath.IndexOf("/" + CandidateDir + "/", System.StringComparison.OrdinalIgnoreCase) >= 0;
        Match verMatch = Regex.Match(fileName, @"^ShotField_SP01_.*_v(\d+)\.apk$", RegexOptions.IgnoreCase);
        bool isCandidateBuild = inCandidateDir || verMatch.Success;

        int maxExisting = GetMaxExistingCandidateVersionCode();
        int minAllowed = Mathf.Max(MinCandidateVersionCode, maxExisting + 1);

        if (isCandidateBuild && File.Exists(fullPath))
            throw new BuildFailedException($"[BuildAndroid] Refusing to overwrite existing candidate APK: {fullPath}");

        string versionCode = System.Environment.GetEnvironmentVariable("SHOTFIELD_VERSION_CODE");
        int resolvedCode;
        if (isCandidateBuild)
        {
            if (string.IsNullOrEmpty(versionCode))
            {
                if (verMatch.Success && int.TryParse(verMatch.Groups[1].Value, out int pathCode))
                    resolvedCode = pathCode;
                else
                    resolvedCode = PlayerSettings.Android.bundleVersionCode;
            }
            else if (!int.TryParse(versionCode, out resolvedCode))
            {
                throw new BuildFailedException($"[BuildAndroid] SHOTFIELD_VERSION_CODE='{versionCode}' is not a valid integer.");
            }

            if (verMatch.Success && int.TryParse(verMatch.Groups[1].Value, out int expectedPathCode) && resolvedCode != expectedPathCode)
                throw new BuildFailedException($"[BuildAndroid] Version code mismatch: path has v{expectedPathCode} but resolved code is {resolvedCode}.");

            if (resolvedCode < MinCandidateVersionCode || resolvedCode <= maxExisting)
                throw new BuildFailedException($"[BuildAndroid] Candidate versionCode={resolvedCode} rejected; must be >= {minAllowed} (min {MinCandidateVersionCode}, maxExisting v{maxExisting}).");
        }
        else
        {
            if (string.IsNullOrEmpty(versionCode))
                resolvedCode = Mathf.Max(MinCandidateVersionCode, PlayerSettings.Android.bundleVersionCode);
            else if (int.TryParse(versionCode, out int parsedCode) && parsedCode >= MinCandidateVersionCode)
                resolvedCode = parsedCode;
            else
                throw new BuildFailedException($"[BuildAndroid] SHOTFIELD_VERSION_CODE must be an integer >= {MinCandidateVersionCode}.");
        }

        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, PackageId);
        PlayerSettings.productName = ProductName;
        // 上次导出 VibeLab Gradle 工程会在 Library 里留下导出开关；打 APK 前必须关掉，否则会导出目录而不是 APK。
        if (EditorUserBuildSettings.exportAsGoogleAndroidProject)
        {
            EditorUserBuildSettings.exportAsGoogleAndroidProject = false;
            Debug.Log("[BuildAndroid] reset exportAsGoogleAndroidProject=false for APK build");
        }
        // 内部包版本号：SHOTFIELD_VERSION 覆盖（如 0.1.1-rc.5）。内部包不进 07_提交包。
        string ver = System.Environment.GetEnvironmentVariable("SHOTFIELD_VERSION");
        if (!string.IsNullOrEmpty(ver))
        {
            PlayerSettings.bundleVersion = ver;
            Debug.Log("[BuildAndroid] bundleVersion -> " + ver);
        }
        else if (isCandidateBuild)
        {
            PlayerSettings.bundleVersion = "0.0.1-sp01." + resolvedCode;
        }
        PlayerSettings.Android.bundleVersionCode = resolvedCode;
        Debug.Log("[BuildAndroid] versionCode=" + PlayerSettings.Android.bundleVersionCode);

        var scenes = new EditorBuildSettingsScene[]
        {
            new EditorBuildSettingsScene(ScenePath, true)
        };
        EditorBuildSettings.scenes = scenes;

        DoBuild(path, "IL2CPP-ARM64");
    }

    static void AssertEyeTrackingSettings()
    {
        string fullPath = Path.Combine(Directory.GetCurrentDirectory(), PicoProjectSettingPath);
        if (!File.Exists(fullPath))
            throw new BuildFailedException($"[BuildAndroid] Missing {PicoProjectSettingPath} at {fullPath}");

        string text = File.ReadAllText(fullPath);
        bool eye = Regex.IsMatch(text, @"\bisEyeTracking:\s*1\b");
        bool cal = Regex.IsMatch(text, @"\bisEyeTrackingCalibration:\s*1\b");
        if (!eye || !cal)
            throw new BuildFailedException($"[BuildAndroid] Eye-tracking pre-build guard failed (isEyeTracking={eye}, isEyeTrackingCalibration={cal}).");
    }

    static int GetMaxExistingCandidateVersionCode()
    {
        string dir = Path.Combine(Directory.GetCurrentDirectory(), CandidateDir);
        if (!Directory.Exists(dir)) return 0;
        int maxCode = 0;
        foreach (string file in Directory.GetFiles(dir, "ShotField_SP01_*.apk"))
        {
            string name = Path.GetFileName(file);
            Match m = Regex.Match(name, @"^ShotField_SP01_.*_v(\d+)\.apk$", RegexOptions.IgnoreCase);
            if (m.Success && int.TryParse(m.Groups[1].Value, out int v) && v > maxCode)
                maxCode = v;
        }
        return maxCode;
    }

    /// <summary>打印当前关键设置，不做任何修改，用来排查「构建出来了但包名不对」这类问题。</summary>
    public static void DumpSettings()
    {
        Debug.Log("=== 构建设置 ===");
        Debug.Log("productName          = " + PlayerSettings.productName);
        Debug.Log("applicationIdentifier= " + PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android));
        Debug.Log("scriptingBackend     = " + PlayerSettings.GetScriptingBackend(NamedBuildTarget.Android));
        Debug.Log("targetArchitectures  = " + PlayerSettings.Android.targetArchitectures);
        Debug.Log("minSdkVersion        = " + PlayerSettings.Android.minSdkVersion);
        Debug.Log("targetSdkVersion     = " + PlayerSettings.Android.targetSdkVersion);
        EditorApplication.Exit(0);
    }

    static void DoBuild(string outPath, string tag)
    {
        var outDir = System.IO.Path.GetDirectoryName(outPath);
        if (!string.IsNullOrEmpty(outDir) && !System.IO.Directory.Exists(outDir))
        {
            System.IO.Directory.CreateDirectory(outDir);
        }

        string[] scenes = new string[] { ScenePath };

        var o = new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = outPath,
            target = BuildTarget.Android,
            options = BuildOptions.None
        };

        var r = BuildPipeline.BuildPlayer(o);
        Debug.Log("BUILD_RESULT[" + tag + "]=" + r.summary.result
            + " ERRORS=" + r.summary.totalErrors
            + " TOTAL_SIZE=" + r.summary.totalSize);

        if (r.summary.result != BuildResult.Succeeded)
        {
            Debug.LogError("构建失败，错误数 " + r.summary.totalErrors);
            if (Application.isBatchMode) EditorApplication.Exit(1);
        }
    }
}

// Change only the temporary build scene, preserving the checked-in baseline for the A/B control.
internal sealed class PicoManagerBuildProbe : IProcessSceneWithReport
{
    public int callbackOrder => 0;

    public void OnProcessScene(Scene scene, BuildReport report)
    {
        if (report == null || report.summary.platform != BuildTarget.Android ||
            scene.path != BuildAndroid.ScenePath) return;
#if PICO_MS_SDK
        // Spatial 单栈等价实现：PXR_Manager 已随旧 VR 栈下线，SpatialAdapterRuntime 接管相机与窗口，
        // 打包内恒为 0；输出格式与旧版保持一致，便于日志比对。
        Debug.Log("[PICO_MANAGER_AB] original=0 packaged=0 (spatial-single-stack)");
#else
        // 旧 PXR 栈 A/B 诊断（保留源码备查；PXR 包已摘除，非 Spatial 构建同样编译通过）
        int count = 0;
        Debug.Log($"[PICO_MANAGER_AB] original={count} packaged={count}");
#endif
    }
}

/// <summary>
/// batchmode 自动构建触发器。
/// 与 SmokeTest 用同一套思路：-executeMethod 在有脚本变更时会被 -quit 抢先，
/// 所以改成域重载后由环境变量触发。
///
/// 但 delayCall 不够——它在域重载后立刻执行，此时 AssetDatabase 可能还在导入，
/// 构建会在 "Compiling Scripts" 阶段被打断。所以改成 update 轮询，
/// 等到不再编译、不再导入时才真正开始。
///
/// 触发条件：SHOTFIELD_BUILD=1
/// </summary>
[InitializeOnLoad]
internal static class BuildAutoRunner
{
    static BuildAutoRunner()
    {
        if (!Application.isBatchMode) return;
        if (System.Environment.GetEnvironmentVariable("SHOTFIELD_BUILD") != "1") return;
        EditorApplication.update += Tick;
    }

    static void Tick()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
        EditorApplication.update -= Tick;
        BuildAndroid.BuildIl2Cpp();
    }
}
