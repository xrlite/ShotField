using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ShotField.Tests.PlayMode
{
    public sealed class V6ElasticCrewAndPerfTests
    {
        // 仅允许无设备 Editor 环境下的 SDK/预览层噪声；其余 Error/Exception 一律视为真实错误。
        static bool IsKnownEnvironmentNoise(string condition, string stack)
        {
            if (string.IsNullOrEmpty(condition)) return false;
            if (condition.Contains("SpatialAdapter Play-to-Device") && condition.Contains("failed to send")) return true;
            // Editor Play-to-PICO 预览层限制（设备端监视器用 Texture2D，不走该通道）
            if (condition.Contains("RenderTextures are not supported by Play-to-PICO")) return true;
            // SDK 6.3 Editor 下 VideoPlayerMetaData 注册时的 Debug.Assert(false)
            if (condition == "Assertion failed" && !string.IsNullOrEmpty(stack)
                && stack.Contains("ByteDance.PICO.SpatialAdapter.VideoPlayerMetaData")) return true;
            return false;
        }

        [UnityTest]
        public IEnumerator V6_ElasticCrew_LivingIdle_AsyncHarness_And_DirtyMonitor_AllPass()
        {
            var suiteType = PlayModeTestHelpers.FindTypeByName("V6PlayModeSuite");
            Assert.IsNotNull(suiteType, "V6PlayModeSuite type missing from Assembly-CSharp");

            var runMethod = suiteType.GetMethod("RunAll", BindingFlags.Public | BindingFlags.Static);
            Assert.IsNotNull(runMethod, "V6PlayModeSuite.RunAll missing");

            var requiredField = suiteType.GetField("RequiredCheckIds", BindingFlags.Public | BindingFlags.Static);
            Assert.IsNotNull(requiredField, "V6PlayModeSuite.RequiredCheckIds missing (必检清单不可被删除)");
            var required = requiredField.GetValue(null) as string[];
            Assert.IsNotNull(required, "RequiredCheckIds must be string[]");
            Assert.GreaterOrEqual(required.Length, 41, "必检清单不得被静默缩减，当前=" + required.Length);

            var failures = new List<string>();
            var passedIds = new HashSet<string>(StringComparer.Ordinal);
            var seenIds = new HashSet<string>(StringComparer.Ordinal);
            var logErrors = new List<string>();
            int allowedNoise = 0;
            int warnings = 0;
            Action<string, bool, string> onCheck = (id, ok, msg) =>
            {
                seenIds.Add(id);
                if (ok) passedIds.Add(id);
                else failures.Add($"[{id}] {msg}");
            };
            Application.LogCallback onLog = (condition, stack, type) =>
            {
                if (type == LogType.Warning) { warnings++; return; }
                if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
                if (IsKnownEnvironmentNoise(condition, stack)) { allowedNoise++; return; }
                if (logErrors.Count < 12) logErrors.Add("[" + type + "] " + condition);
            };

            var prevIgnore = LogAssert.ignoreFailingMessages;
            // 设 true 只是接管错误判定权（Unity Test Framework 默认遇 Error 直接判失败）；
            // 下面用 onLog 手动收集并在结尾断言「零未预期错误」，不是关闭审计。
            LogAssert.ignoreFailingMessages = true;
            Application.logMessageReceived += onLog;
            try
            {
                var routine = runMethod.Invoke(null, new object[] { onCheck }) as IEnumerator;
                Assert.IsNotNull(routine, "V6PlayModeSuite.RunAll did not return IEnumerator");
                yield return routine;
            }
            finally
            {
                Application.logMessageReceived -= onLog;
                LogAssert.ignoreFailingMessages = prevIgnore;
            }

            var missing = new List<string>();
            for (int i = 0; i < required.Length; i++)
                if (!passedIds.Contains(required[i])) missing.Add(required[i]);

            Debug.Log($"[V6TEST] passed={passedIds.Count} required={required.Length} seen={seenIds.Count} failures={failures.Count} " +
                      $"warnings={warnings} allowedNoise={allowedNoise} unexpectedErrors={logErrors.Count}");

            Assert.IsEmpty(missing, "必检项缺失或未通过（禁止静默减少检查项）：\n" + string.Join("\n", missing));
            Assert.IsEmpty(failures, "V6 checks failed:\n" + string.Join("\n", failures));
            Assert.IsEmpty(logErrors, "运行期出现未预期 Error/Exception（未被白名单放行）：\n" + string.Join("\n", logErrors));
            Assert.GreaterOrEqual(passedIds.Count, required.Length, $"Expected >={required.Length} V6 checks to pass, got {passedIds.Count}");
        }
    }
}
