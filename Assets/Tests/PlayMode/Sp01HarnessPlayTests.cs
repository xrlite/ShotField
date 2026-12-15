using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ShotField.Tests.PlayMode
{
    public sealed class Sp01HarnessPlayTests
    {
        static Type FindSuiteType() =>
            Type.GetType("ShotField.SP01.Harness.Sp01HarnessTakeoverSuite, Assembly-CSharp", false);

        [Test]
        public void Harness_ContractValidationAndSeamChecks_Pass()
        {
            var t = FindSuiteType();
            Assert.IsNotNull(t, "Sp01HarnessTakeoverSuite type missing in Assembly-CSharp");
            var m = t.GetMethod("RunContractAndSeamUnitChecks", BindingFlags.Public | BindingFlags.Static);
            Assert.IsNotNull(m, "RunContractAndSeamUnitChecks missing");
            m.Invoke(null, null);
        }

        [UnityTest]
        public IEnumerator Harness_DirectorTakeover_FullCycle_VerifiesLocksReloadAndUndo()
        {
            bool prevIgnore = LogAssert.ignoreFailingMessages;
            LogAssert.ignoreFailingMessages = true;
            var load = SceneManager.LoadSceneAsync("Assets/Scenes/SP01_Studio.unity", LoadSceneMode.Single);
            while (load != null && !load.isDone) yield return null;
            yield return null;
            LogAssert.ignoreFailingMessages = prevIgnore;

            var t = FindSuiteType();
            Assert.IsNotNull(t, "Sp01HarnessTakeoverSuite type missing");
            var m = t.GetMethod("RunDirectorTakeoverCoroutine", BindingFlags.Public | BindingFlags.Static);
            Assert.IsNotNull(m, "RunDirectorTakeoverCoroutine missing");
            var routine = m.Invoke(null, null) as IEnumerator;
            Assert.IsNotNull(routine, "Coroutine handle null");
            yield return routine;
        }
    }
}
