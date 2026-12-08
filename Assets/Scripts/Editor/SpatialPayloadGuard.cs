// 构建载荷守卫：只做「断言 + 取证」，不造载荷。
//
// 背景（12-08 实测）：SpatialAdapter 的载荷投递是
//   Temp/SpatialAdapterExport → Assets/StreamingAssets/SpatialAdapterExport → 打包
// 构建结束后最终目录会被 CleanFinalBuildDirectory() 清掉，所以「StreamingAssets 为空」不能当失败证据。
// 真正能判生死的只有两处：① 构建期 0 条 LogType.Error（闸二）；② 构建后 gradle 的
// unityLibrary/src/main/assets/SpatialAdapterExport 里有没有场景 glb。
//
// 本类不预拷贝旧载荷（那会把上一次的 glb 伪造成这一次的成功），只在构建后硬校验并抛失败。
// 判据日志：PAYLOAD_CHECK exists=<bool> bytes=<B> path=<...>

using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

public sealed class SpatialPayloadGuard : IPreprocessBuildWithReport, IPostprocessBuildWithReport
{
    const string ExportFolder = "SpatialAdapterExport";
    const string SceneFolderUnderExport = "Assets/Scenes";
    const string BuildScenePath = "Assets/Scenes/SP01_MVP.unity";

    static DateTime s_BuildStartUtc;

    public int callbackOrder => -100;

    public void OnPreprocessBuild(BuildReport report)
    {
        s_BuildStartUtc = DateTime.UtcNow;

        int enabled = 0;
        string names = "";
        foreach (var s in EditorBuildSettings.scenes)
        {
            if (!s.enabled) continue;
            enabled++;
            names += Path.GetFileNameWithoutExtension(s.path) + " ";
        }
        Debug.Log($"SCENE_SET enabled={enabled} build=1 names={names.Trim()}");

        string temp = Path.Combine(Directory.GetCurrentDirectory(), "Temp", ExportFolder);
        Debug.Log("PAYLOAD_PRECOPY skipped=1 reason=wait-for-exporter " + Describe(temp));

        if (enabled != 1)
            throw new BuildFailedException($"SCENE_SET_MISMATCH enabled={enabled} expect=1（B0-3 要求构建场景表只留 SP01_MVP）");
    }

    public void OnPostprocessBuild(BuildReport report)
    {
        string scene = Path.GetFileNameWithoutExtension(BuildScenePath);
        string assets = FindGradleAssets();
        if (assets == null)
        {
            Debug.LogError("PAYLOAD_CHECK exists=False bytes=0 path=<not-found>");
            throw new BuildFailedException("PAYLOAD_MISSING：找不到 gradle 的 unityLibrary/src/main/assets，无法确认载荷。");
        }

        string exportDir = Path.Combine(assets, ExportFolder);
        string glb = Path.Combine(exportDir, SceneFolderUnderExport.Replace('/', Path.DirectorySeparatorChar), scene + ".unity.glb");
        long bytes = File.Exists(glb) ? new FileInfo(glb).Length : 0;

        Debug.Log($"PAYLOAD_CHECK exists={File.Exists(glb)} bytes={bytes} path={glb}");
        Debug.Log("PAYLOAD_TOTAL " + Describe(exportDir));

        if (bytes <= 0)
            throw new BuildFailedException($"PAYLOAD_MISSING：{glb} 不存在或为 0 字节。构建期可能有 LogType.Error（闸二），或 enabled 场景数与构建场景数不一致（闸三）。");
    }

    static string FindGradleAssets()
    {
        string root = Directory.GetCurrentDirectory();
        string[] candidates =
        {
            "Temp/gradleOut/unityLibrary/src/main/assets",
            "Library/Bee/Android/Prj/IL2CPP/Gradle/unityLibrary/src/main/assets",
            "Library/Bee/Android/Prj/Gradle/unityLibrary/src/main/assets"
        };
        for (int i = 0; i < candidates.Length; i++)
        {
            string p = Path.Combine(root, candidates[i].Replace('/', Path.DirectorySeparatorChar));
            if (Directory.Exists(p)) return p;
        }
        return null;
    }

    static string Describe(string dir)
    {
        if (!Directory.Exists(dir)) return $"dir=<missing> {dir}";
        var files = Directory.GetFiles(dir, "*", SearchOption.AllDirectories);
        long total = 0;
        DateTime latest = DateTime.MinValue;
        for (int i = 0; i < files.Length; i++)
        {
            var fi = new FileInfo(files[i]);
            total += fi.Length;
            if (fi.LastWriteTimeUtc > latest) latest = fi.LastWriteTimeUtc;
        }
        string fresh = latest == DateTime.MinValue ? "no-files" : (latest >= s_BuildStartUtc.AddMinutes(-10) ? "fresh" : "stale");
        return $"files={files.Length} bytes={total} latestUtc={(latest == DateTime.MinValue ? "-" : latest.ToString("HH:mm:ss"))} {fresh}";
    }
}
