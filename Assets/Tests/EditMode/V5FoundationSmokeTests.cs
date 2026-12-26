using System;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace ShotField.Tests.EditMode
{
    public sealed class V5FoundationSmokeTests
    {
        [Test]
        public void V5Foundation_OfflineFoundationSmoke_Passes()
        {
            string root = Path.Combine(Path.GetTempPath(), "ShotFieldV5Smoke_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            var suiteType = Type.GetType("ShotField.SP01.V5.V5SmokeSuite, Assembly-CSharp", false);
            Assert.IsNotNull(suiteType, "V5SmokeSuite type missing in Assembly-CSharp");
            var method = suiteType.GetMethod("RunReport", BindingFlags.Public | BindingFlags.Static);
            Assert.IsNotNull(method, "V5SmokeSuite.RunReport missing");

            string report = null;
            try
            {
                report = method.Invoke(null, new object[] { root }) as string;
            }
            finally
            {
                // EditMode 下聚合 Sp01HarnessExecutor 可能创建临时场景对象，测试结束立即清理。
                var castPath = GameObject.Find("[Sp01CastPath]");
                if (castPath != null) UnityEngine.Object.DestroyImmediate(castPath);
            }

            Debug.Log(report);
            Assert.IsNotNull(report, "V5 smoke report is null");
            Assert.IsFalse(report.Contains("[FAIL]"), report);
            Assert.IsTrue(report.Contains("[PASS]"), report);
        }
    }
}
