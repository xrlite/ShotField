using System;
using System.Collections;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using ShotField.RuntimeUI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ShotField.Tests.PlayMode
{
    [TestFixture]
    public sealed class V5Step4VideoExportTests
    {
        const string OutDir = @"F:\pico\05_验证记录\2026-12\20261217_v5_step4";
        string _createdProject;
        object _priorOfflineChoice;
        bool _restoredChoice;
        bool _priorIgnoreLogs;

        static Type T(string name)
        {
            var t = PlayModeTestHelpers.FindTypeByName(name);
            Assert.IsNotNull(t, "Missing type " + name);
            return t;
        }

        static object Get(Type t, object target, string name)
        {
            var p = t.GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static);
            if (p != null) return p.GetValue(target);
            var f = t.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static);
            return f != null ? f.GetValue(target) : null;
        }

        static object Call(Type t, object target, string name, params object[] args)
        {
            foreach (var m in t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance))
            {
                if (m.Name != name || m.GetParameters().Length != (args != null ? args.Length : 0)) continue;
                return m.Invoke(target, args);
            }
            Assert.Fail("Missing method " + t.Name + "." + name + "/" + (args != null ? args.Length : 0));
            return null;
        }

        static IEnumerator WaitFrames(int n)
        {
            for (int i = 0; i < n; i++) yield return null;
        }

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _priorIgnoreLogs = LogAssert.ignoreFailingMessages;
            LogAssert.ignoreFailingMessages = true;
            var guideT = PlayModeTestHelpers.FindTypeByName("Sp01GuideCard");
            var choice = guideT?.GetField("offlineChoice", BindingFlags.NonPublic | BindingFlags.Static);
            if (choice != null)
            {
                _priorOfflineChoice = choice.GetValue(null);
                choice.SetValue(null, true);
                _restoredChoice = true;
            }
            LabFeatureFlags.SetOfflineDemo(true);
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            var prev = LogAssert.ignoreFailingMessages;
            LogAssert.ignoreFailingMessages = true;
            try
            {
                LabFeatureFlags.SetOfflineDemo(false);
                if (_restoredChoice)
                {
                    var guideT = PlayModeTestHelpers.FindTypeByName("Sp01GuideCard");
                    var choice = guideT?.GetField("offlineChoice", BindingFlags.NonPublic | BindingFlags.Static);
                    choice?.SetValue(null, _priorOfflineChoice);
                    _restoredChoice = false;
                }
                var projectsT = PlayModeTestHelpers.FindTypeByName("Sp01Projects");
                if (projectsT != null)
                {
                    bool home = (bool)Get(projectsT, null, "Home");
                    if (!home) Call(projectsT, null, "Open", "home");
                    if (!string.IsNullOrEmpty(_createdProject))
                    {
                        string dir = Path.Combine(ShotField.Core.SceneEditStateStore.DefaultFolder(), "Projects", _createdProject);
                        if (Directory.Exists(dir)) Call(projectsT, null, "Archive", _createdProject);
                        _createdProject = null;
                    }
                }
                yield return WaitFrames(4);
            }
            finally
            {
                LogAssert.ignoreFailingMessages = prev;
                LogAssert.ignoreFailingMessages = _priorIgnoreLogs;
            }
        }

        [UnityTest]
        public IEnumerator Step4_Export16x9SampleVideo_FromRecordedShots()
        {
            LogAssert.ignoreFailingMessages = true;
            yield return SceneManager.LoadSceneAsync("Assets/Scenes/SP01_Studio.unity", LoadSceneMode.Single);
            yield return WaitFrames(8);
            var chanT = T("Sp01SpatialChannel");
            var projectsT = T("Sp01Projects");
            var channel = UnityEngine.Object.FindAnyObjectByType(chanT);
            Assert.IsNotNull(channel, "SpatialChannel missing");
            Call(chanT, channel, "HandleActionTap", "ACT_PROJECT_ideabus");
            yield return WaitFrames(4);
            float deadline = Time.realtimeSinceStartup + 20f;
            while ((bool)Get(projectsT, null, "Home") && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.IsFalse((bool)Get(projectsT, null, "Home"), "must leave home");
            _createdProject = Get(projectsT, null, "CurrentId") as string;
            yield return WaitFrames(4);
            var stageCompT = T("Sp01ProjectStage");
            var stageComp = UnityEngine.Object.FindAnyObjectByType(stageCompT, FindObjectsInactive.Include);
            while (stageComp != null && (bool)Get(stageCompT, stageComp, "IsSeedingIdea") && Time.realtimeSinceStartup < deadline)
                yield return null;
            yield return WaitFrames(6);

            var rootT = T("Sp01Root");
            var root = Get(rootT, null, "Instance");
            Assert.IsNotNull(root, "Sp01Root missing");
            var dirT = T("Sp01TakeDirector");
            var director = UnityEngine.Object.FindAnyObjectByType(dirT);
            Assert.IsNotNull(director, "Sp01TakeDirector missing");

            // 实拍 A 机位
            Assert.IsTrue((bool)Call(rootT, root, "StartTake"), "start take A");
            yield return new WaitForSeconds(0.5f);
            Assert.IsTrue((bool)Call(rootT, root, "StopTake"), "stop take A");
            yield return WaitFrames(4);
            // 切 B 机位并实拍
            Call(dirT, director, "Adjust", "swap", null, 5f);
            yield return WaitFrames(3);
            Assert.IsTrue((bool)Call(rootT, root, "StartTake"), "start take B");
            yield return new WaitForSeconds(0.5f);
            Assert.IsTrue((bool)Call(rootT, root, "StopTake"), "stop take B");
            yield return WaitFrames(4);
            Call(dirT, director, "Adjust", "swap", null, 5f);
            yield return WaitFrames(3);
            Call(dirT, director, "SaveBoth");
            yield return WaitFrames(3);

            var exT = T("Sp01ExportBridge");
            var ex = UnityEngine.Object.FindAnyObjectByType(exT);
            Assert.IsNotNull(ex, "Sp01ExportBridge missing");
            Call(exT, ex, "ExportTimelineVideo", 2.0f);
            yield return WaitFrames(3);
            var recT = T("VideoRecorderController");
            int guard = 0;
            while (guard++ < 900)
            {
                var recs = UnityEngine.Object.FindObjectsByType(recT, FindObjectsInactive.Include);
                bool recording = false;
                for (int i = 0; i < recs.Length; i++)
                {
                    var c = recs[i] as Component;
                    if (c != null && (bool)Get(recT, c, "IsRecording")) recording = true;
                }
                if (!recording && guard > 6) break;
                yield return null;
            }
            yield return WaitFrames(6);
            string videoPath = Get(exT, ex, "LastVideoPath") as string;
            if (string.IsNullOrEmpty(videoPath))
            {
                string saved = PlayerPrefs.GetString("sp01.lastVideoPath", "");
                videoPath = saved;
            }
            Assert.IsFalse(string.IsNullOrEmpty(videoPath), "video path must be recorded; guard=" + guard);
            Assert.IsTrue(File.Exists(videoPath), "video file must exist: " + videoPath);
            long size = new FileInfo(videoPath).Length;
            Assert.Greater(size, 50_000L, "video file should not be empty: " + size);
            Directory.CreateDirectory(OutDir);
            string dest = Path.Combine(OutDir, "20261217_2340_V5Step4_16x9实测样片.mp4");
            File.Copy(videoPath, dest, true);
            Debug.Log("[V5STEP4] video exported " + dest + " size=" + size);
            yield return WaitFrames(2);
        }
    }
}
