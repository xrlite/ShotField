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
        [UnityTest]
        public IEnumerator V6_ElasticCrew_LivingIdle_AsyncHarness_And_DirtyMonitor_AllPass()
        {
            var suiteType = PlayModeTestHelpers.FindTypeByName("V6PlayModeSuite");
            Assert.IsNotNull(suiteType, "V6PlayModeSuite type missing from Assembly-CSharp");

            var runMethod = suiteType.GetMethod("RunAll", BindingFlags.Public | BindingFlags.Static);
            Assert.IsNotNull(runMethod, "V6PlayModeSuite.RunAll missing");

            var failures = new List<string>();
            int passed = 0;
            Action<string, bool, string> onCheck = (id, ok, msg) =>
            {
                if (ok) passed++;
                else failures.Add($"[{id}] {msg}");
            };

            var prevIgnore = LogAssert.ignoreFailingMessages;
            LogAssert.ignoreFailingMessages = true;
            try
            {
                var routine = runMethod.Invoke(null, new object[] { onCheck }) as IEnumerator;
                Assert.IsNotNull(routine, "V6PlayModeSuite.RunAll did not return IEnumerator");
                yield return routine;
            }
            finally
            {
                LogAssert.ignoreFailingMessages = prevIgnore;
            }

            Debug.Log($"[V6TEST] passed={passed} failures={failures.Count}");
            Assert.GreaterOrEqual(passed, 18, $"Expected >=18 V6 checks to pass, got {passed}");
            Assert.IsEmpty(failures, "V6 checks failed:\n" + string.Join("\n", failures));
        }
    }
}
