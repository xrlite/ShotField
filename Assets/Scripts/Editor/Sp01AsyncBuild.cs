// 异步构建入口：给 MCP 用。
//
// 为什么不在 execute_code 里直接 BuildPlayer：IL2CPP 一次 6–12 分钟，
// MCP 的请求会被客户端超时取消，取消之后那条构建其实没跑起来（实测 CPU 不涨、无 il2cpp 进程）。
// 所以这里只把任务排进 EditorApplication.delayCall 就立刻返回，构建在编辑器里自己跑完，
// 结果写 Logs/sp01_build_v50.txt，外部轮询文件即可。

using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace ShotField.EditorTools
{
    public static class Sp01AsyncBuild
    {
        const string Scene = "Assets/Scenes/SP01_Studio.unity";
        const string ApkName = "ShotField_SP01_b0_v52.apk";

        static bool _running;

        /// <summary>
        /// 域重载后自动检查请求旗标。为什么绕这一圈：MCP 的 execute_code 里既不能同步跑
        /// BuildPlayer（客户端超时会取消，且构建实际没启动），delayCall 也排不上队，
        /// 只有在脚本重编译后的 InitializeOnLoad 里才稳定拿到一次主线程执行机会。
        /// 用法：先建 Logs/build_request.flag，再 touch 任意 .cs 触发重编译。
        /// </summary>
        [InitializeOnLoadMethod]
        static void AutoKick()
        {
            if (Application.isBatchMode) return;
            string proj = Path.GetDirectoryName(Application.dataPath);
            string flag = Path.Combine(proj, "Logs", "build_request.flag");
            if (!File.Exists(flag)) return;
            try { File.Delete(flag); } catch { }
            EditorApplication.update += WaitThenBuild;
        }

        static void WaitThenBuild()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            EditorApplication.update -= WaitThenBuild;
            Run();
        }

        /// <summary>batchmode 入口：Unity.exe -batchmode -executeMethod ShotField.EditorTools.Sp01AsyncBuild.RunBatch</summary>
        public static void RunBatch()
        {
            Run();
            EditorApplication.Exit(0);
        }

        /// <summary>同步入口：会阻塞编辑器主线程 6–12 分钟，外部只在必须时直调。</summary>
        public static void KickNow() { Run(); }

        public static string Kick()
        {
            if (_running) return "running";
            _running = true;
            EditorApplication.delayCall += Run;
            return "queued";
        }

        static void Run()
        {
            string proj = Path.GetDirectoryName(Application.dataPath);
            string outApk = Path.Combine(proj, "Builds", "Android", ApkName);
            string logPath = Path.Combine(proj, "Logs", "sp01_build_v52.txt");

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(outApk));
                Directory.CreateDirectory(Path.Combine(proj, "Logs"));

                PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
                PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
                PlayerSettings.Android.bundleVersionCode = 52;
                PlayerSettings.bundleVersion = "0.0.1-sp01.52";

                File.WriteAllText(logPath, "[SP01BUILD] start " + DateTime.Now.ToString("HH:mm:ss") + "\n");

                var opt = new BuildPlayerOptions
                {
                    scenes = new[] { Scene },
                    locationPathName = outApk,
                    target = BuildTarget.Android,
                    options = BuildOptions.None
                };
                var r = BuildPipeline.BuildPlayer(opt);
                var s = r.summary;
                File.AppendAllText(logPath,
                    $"[SP01BUILD] result={s.result} errors={s.totalErrors} size={s.totalSize} out={outApk}\n");
                Debug.Log($"[SP01BUILD] result={s.result} errors={s.totalErrors} size={s.totalSize}");
            }
            catch (Exception e)
            {
                File.AppendAllText(logPath, "[SP01BUILD] EX " + e.GetType().Name + " " + e.Message + "\n");
                Debug.LogError("[SP01BUILD] " + e);
            }
            finally
            {
                _running = false;
            }
        }
    }
}
// trigger-v49-a
// trigger-v52-a
