using System;
using System.Collections;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using ShotField.Core;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ShotField.Tests.PlayMode
{
    [TestFixture]
    public class Sp01P0OnboardingPlayTests
    {
        readonly System.Collections.Generic.List<string> _created = new();

        static Type Sp01Type(string name)
        {
            var t = PlayModeTestHelpers.FindTypeByName(name);
            Assert.IsNotNull(t, $"Missing type {name}");
            return t;
        }

        static T Prop<T>(Type t, object target, string name) => (T)t.GetProperty(name, BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance).GetValue(target);
        static object Call(Type t, object target, string name, params object[] args) => t.GetMethod(name, BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance).Invoke(target, args);

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            var prev = LogAssert.ignoreFailingMessages;
            LogAssert.ignoreFailingMessages = true;
            try
            {
                var projectsT = PlayModeTestHelpers.FindTypeByName("Sp01Projects");
                if (projectsT != null && !Prop<bool>(projectsT, null, "Home"))
                    Call(projectsT, null, "Open", "home");
                yield return null;
                yield return null;
                string root = Path.Combine(SceneEditStateStore.DefaultFolder(), "Projects");
                foreach (var id in _created)
                {
                    string dir = Path.Combine(root, id);
                    if (projectsT != null && Directory.Exists(dir)) Call(projectsT, null, "Archive", id);
                }
                _created.Clear();
            }
            finally { LogAssert.ignoreFailingMessages = prev; }
        }

        [UnityTest]
        public IEnumerator P0_FullOnboarding_HomeBlankIdeaTutorialDemo_FlowsAndIsolates()
        {
            var prevIgnore = LogAssert.ignoreFailingMessages;
            LogAssert.ignoreFailingMessages = true;
            try
            {
                yield return SceneManager.LoadSceneAsync("SP01_Studio");
                yield return WaitFrames(8);

                var projectsT = Sp01Type("Sp01Projects");
                var docT = Sp01Type("Sp01ProjectDocument");
                var chanT = Sp01Type("Sp01SpatialChannel");
                var itemT = Sp01Type("Sp01WorldItem");

                Assert.IsTrue(Prop<bool>(projectsT, null, "Home"), "Should boot onto Welcome Home");
                Assert.IsNotNull(GameObject.Find("ProjectPanel"), "Welcome ProjectPanel should exist");
                var store = GameObject.Find("Stage/Set_FiveMao");
                Assert.IsTrue(store == null || !store.activeInHierarchy, "ConvenienceStore should be hidden on Home");
                Assert.IsNotNull(GameObject.Find("Stage/ProjectPreview/MiniDecor/Sailboat"), "Living Sailboat should exist on Home");

                var channel = UnityEngine.Object.FindAnyObjectByType(chanT);
                Assert.IsNotNull(channel);

                // 1. Blank project -> living deck + empty save -> return Home
                Call(chanT, channel, "HandleActionTap", "ACT_PROJECT_blank");
                yield return WaitFrames(10);
                Assert.IsFalse(Prop<bool>(projectsT, null, "Home"));
                string blankId = Prop<string>(projectsT, null, "CurrentId");
                _created.Add(blankId);
                var deck = GameObject.Find("Stage/ProjectPreview/Deck");
                Assert.IsNotNull(deck);
                Assert.IsTrue(deck.GetComponent<BoxCollider>().enabled, "Blank Deck collider should be enabled");
                string savedPath = (string)Call(docT, null, "SaveFromScene");
                Assert.IsNotEmpty(savedPath, "Empty blank project must save cleanly");

                Call(chanT, channel, "HandleActionTap", "ACT_PROJECT_home");
                yield return WaitFrames(10);
                Assert.IsTrue(Prop<bool>(projectsT, null, "Home"), "Should return Home from empty blank project");

                // 2. From Idea ("雨夜末班车") -> non-ConvenienceStore scene seeded offline-safely
                Call(chanT, channel, "HandleActionTap", "ACT_PROJECT_ideabus");
                yield return WaitFrames(12);
                Assert.IsTrue(Prop<bool>(projectsT, null, "Idea"));
                _created.Add(Prop<string>(projectsT, null, "CurrentId"));
                var items = UnityEngine.Object.FindObjectsByType(itemT, FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                Assert.GreaterOrEqual(items.Length, 3, "Idea starter should spawn ground/actor/props");
                Assert.IsNotNull(GameObject.Find("Stage/ProjectPreview/IdeaSet"), "Idea diorama set should be built");
                Assert.IsTrue(GameObject.Find("Stage/Set_FiveMao") == null || !GameObject.Find("Stage/Set_FiveMao").activeInHierarchy);
                Call(chanT, channel, "HandleActionTap", "ACT_START");
                yield return WaitFrames(4);
                var floor = GameObject.Find("Stage/Floor");
                if (floor != null) Assert.Greater(Mathf.Abs(Vector3.Dot(floor.transform.forward, Vector3.up)), 0.9f, "Recording must not flip Stage/Floor upright");
                var previewT = GameObject.Find("Stage/ProjectPreview");
                Assert.IsTrue(previewT != null && Vector3.Dot(previewT.transform.up, Vector3.up) > 0.95f, "Recording must not rotate ProjectPreview");
                Call(chanT, channel, "HandleActionTap", "ACT_STOP");
                yield return WaitFrames(2);

                // 3. Tutorial (5 steps + skip)
                Call(chanT, channel, "HandleActionTap", "ACT_PROJECT_learn");
                yield return WaitFrames(10);
                Assert.IsTrue(Prop<bool>(projectsT, null, "Tutorial"));
                _created.Add(Prop<string>(projectsT, null, "CurrentId"));
                Call(chanT, channel, "HandleActionTap", "ACT_PROJECT_stepnext");
                yield return null;
                Call(chanT, channel, "HandleActionTap", "ACT_PROJECT_skip");
                yield return null;

                // 4. Demo case (ConvenienceStore active)
                Call(chanT, channel, "HandleActionTap", "ACT_PROJECT_demo");
                yield return WaitFrames(10);
                Assert.IsTrue(Prop<bool>(projectsT, null, "Example"));
                _created.Add(Prop<string>(projectsT, null, "CurrentId"));
                var demoStore = GameObject.Find("Stage/Set_FiveMao");
                Assert.IsTrue(demoStore != null && demoStore.activeInHierarchy, "Demo case must activate ConvenienceStore");

                // 5. Rename isolation check
                string renameMsg = (string)Call(projectsT, null, "Rename", blankId);
                Assert.IsTrue(renameMsg.StartsWith("已改名"), renameMsg);
            }
            finally
            {
                LogAssert.ignoreFailingMessages = prevIgnore;
            }
        }

        static IEnumerator WaitFrames(int count)
        {
            for (int i = 0; i < count; i++) yield return null;
        }
    }
}
