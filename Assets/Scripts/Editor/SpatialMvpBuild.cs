// SP01_MVP 专用出包入口（不改 BuildAndroid.cs、不动 SC01_Main 场景文件）。
//
// B0-2 改造点：
//   1) 场景不再写死在代码里：从 EditorBuildSettings 取 enabled 项，必须恰好 1 个且是 SP01_MVP，
//      否则直接失败（避免「脚本传 1 个场景、工程有 2 个 enabled」→ 闸三 OnSceneProcessed 永不触发）。
//   2) versionCode 自增 + bundleVersion 带版本号，新旧包可区分（12-08 两次构建同为 29 导致取证混乱）。
//   3) 只在真 batchmode 下 Exit：从编辑器（MCP/菜单）调用时绝不能退出编辑器。
//
// 用法（必须新进程，才能绕开 SpatialAdapter 的 errorExists 会话级锁存）：
//   Unity.exe -projectPath F:\pico\04_Project\ShotField -executeMethod SpatialMvpBuild.BuildMvp
//            -logFile Logs/sp01_build.log -quit
// 警告：`-batchmode -executeMethod` 是已验证死路（12-08 §9），不要加 -batchmode。

using System;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class SpatialMvpBuild
{
    public const string ScenePath = "Assets/Scenes/SP01_Studio.unity";
    const string OutDir = "Builds/Android";
    const string Pkg = "com.haoyunlai.shotfield";

    public static void BuildMvp()
    {
        try
        {
            int code = AssertSingleScene();
            string apk = OutputPath(code);

            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, Pkg);
            PlayerSettings.productName = "ShotField";
            PlayerSettings.Android.bundleVersionCode = code;
            PlayerSettings.bundleVersion = "0.0.1-sp01." + code;
            EditorUserBuildSettings.buildAppBundle = false;
            EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;
            AssetDatabase.SaveAssets();

            Debug.Log($"BUILD_START scenes=1 code={code} version={PlayerSettings.bundleVersion} out={apk}");

            var opts = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = apk,
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = BuildOptions.None
            };
            var report = BuildPipeline.BuildPlayer(opts);
            var s = report.summary;
            Debug.Log("BUILD_RESULT " + s.result + " size=" + s.totalSize + " errors=" + s.totalErrors
                + " warnings=" + s.totalWarnings + " time=" + s.totalTime + " out=" + apk);

            Quit(s.result == BuildResult.Succeeded ? 0 : 1);
        }
        catch (Exception e)
        {
            Debug.LogError("BUILD_RESULT Failed " + e);
            Quit(1);
        }
    }

    /// <summary>取 enabled 场景，强制恰好一个且为 SP01_MVP；返回递增后的 versionCode。</summary>
    static int AssertSingleScene()
    {
        var scenes = EditorBuildSettings.scenes;
        int enabled = 0;
        string only = null;
        for (int i = 0; i < scenes.Length; i++)
        {
            if (!scenes[i].enabled) continue;
            enabled++;
            only = scenes[i].path;
        }
        if (enabled != 1 || only != ScenePath)
            throw new BuildFailedException($"SCENE_SET_MISMATCH enabled={enabled} only={only} expect={ScenePath}");

        Debug.Log($"SCENE_SET ok enabled=1 path={only}");
        return Mathf.Max(1, PlayerSettings.Android.bundleVersionCode + 1);
    }

    static string OutputPath(int code)
    {
        string dir = System.IO.Path.Combine(System.IO.Directory.GetCurrentDirectory(), OutDir);
        if (!System.IO.Directory.Exists(dir)) System.IO.Directory.CreateDirectory(dir);
        return System.IO.Path.Combine(dir, $"ShotField_SP01_b0_v{code}.apk").Replace('\\', '/');
    }

    /// <summary>只在 batchmode 下退出编辑器：编辑器内调用必须留在原会话。</summary>
    static void Quit(int code)
    {
        if (Application.isBatchMode) EditorApplication.Exit(code);
    }
}
