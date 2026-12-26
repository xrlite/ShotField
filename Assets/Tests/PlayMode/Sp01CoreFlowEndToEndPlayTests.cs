using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using ShotField.Core;
using ShotField.RuntimeUI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ShotField.Tests.PlayMode
{
    [TestFixture]
    public sealed class Sp01CoreFlowEndToEndPlayTests
    {
        readonly List<string> _createdProjects = new List<string>();
        object _priorOfflineChoice;
        bool _restoredOfflineChoice;

        static Type Sp01Type(string name)
        {
            var t = PlayModeTestHelpers.FindTypeByName(name);
            Assert.IsNotNull(t, $"Missing type {name}");
            return t;
        }

        static T Prop<T>(Type t, object target, string name) =>
            (T)t.GetProperty(name, BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance).GetValue(target);

        static object Call(Type t, object target, string name, params object[] args) =>
            t.GetMethod(name, BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance).Invoke(target, args);

        static IEnumerator WaitFrames(int count)
        {
            for (int i = 0; i < count; i++) yield return null;
        }

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            var choice = Sp01Type("Sp01GuideCard").GetField("offlineChoice", BindingFlags.NonPublic | BindingFlags.Static);
            if (choice != null)
            {
                _priorOfflineChoice = choice.GetValue(null);
                choice.SetValue(null, true);
                _restoredOfflineChoice = true;
            }
            LabFeatureFlags.ResetDefaults();
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            var prev = LogAssert.ignoreFailingMessages;
            LogAssert.ignoreFailingMessages = true;
            try
            {
                var cmdT = PlayModeTestHelpers.FindTypeByName("Sp01CommandMap");
                var rootT = PlayModeTestHelpers.FindTypeByName("Sp01Root");
                var root = rootT != null ? Prop<UnityEngine.Object>(rootT, null, "Instance") : null;
                var railT = PlayModeTestHelpers.FindTypeByName("Sp01ToolRail");
                var recProp = railT?.GetProperty("Recording", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                if (recProp != null && (bool)recProp.GetValue(null))
                {
                    if (root != null) Call(rootT, root, "StopTake");
                }

                var onSiteT = PlayModeTestHelpers.FindTypeByName("Sp01OnSite");
                var onSite = onSiteT != null ? UnityEngine.Object.FindAnyObjectByType(onSiteT, FindObjectsInactive.Include) : null;
                if (onSite != null && Prop<bool>(onSiteT, onSite, "Inside"))
                    Call(onSiteT, onSite, "Exit");

                var hostT = PlayModeTestHelpers.FindTypeByName("Sp01WorkspaceHost");
                var host = hostT != null ? UnityEngine.Object.FindAnyObjectByType(hostT, FindObjectsInactive.Include) : null;
                if (host != null && Prop<bool>(hostT, host, "Ready"))
                    hostT.GetMethod("SetMode", new[] { typeof(string) })?.Invoke(host, new object[] { "scene" });

                var exportT = PlayModeTestHelpers.FindTypeByName("Sp01ExportBridge");
                var exportBridge = exportT != null ? UnityEngine.Object.FindAnyObjectByType(exportT, FindObjectsInactive.Include) : null;
                if (exportBridge != null)
                {
                    var comp = exportT.GetField("comparison")?.GetValue(exportBridge);
                    if (comp != null) comp.GetType().GetMethod("Stop")?.Invoke(comp, null);
                }

                var deskT = PlayModeTestHelpers.FindTypeByName("Sp01EditDesk");
                var desk = deskT != null ? UnityEngine.Object.FindAnyObjectByType(deskT, FindObjectsInactive.Include) : null;
                if (desk != null && Prop<bool>(deskT, desk, "IsOpen"))
                    Call(deskT, desk, "Handle", "ACT_DESK_CLOSE");

                var netPanelT = PlayModeTestHelpers.FindTypeByName("Sp01NetworkPanel");
                var netPanel = netPanelT != null ? UnityEngine.Object.FindAnyObjectByType(netPanelT, FindObjectsInactive.Include) : null;
                if (netPanel != null) Call(netPanelT, netPanel, "SetOpen", false);

                var labPanelT = PlayModeTestHelpers.FindTypeByName("Sp01LabPanel");
                var labPanel = labPanelT != null ? UnityEngine.Object.FindAnyObjectByType(labPanelT, FindObjectsInactive.Include) : null;
                if (labPanel != null) Call(labPanelT, labPanel, "SetOpen", false);

                var audLabT = PlayModeTestHelpers.FindTypeByName("Sp01AudienceLab");
                var audLab = audLabT != null ? UnityEngine.Object.FindAnyObjectByType(audLabT, FindObjectsInactive.Include) : null;
                if (audLab != null)
                {
                    if (Prop<bool>(audLabT, audLab, "IsReviewActive"))
                        Call(audLabT, audLab, "StopAudienceReview", false);
                    Call(audLabT, audLab, "ClearHotspots");
                }

                var bridgeT = PlayModeTestHelpers.FindTypeByName("Sp01NetworkBridge");
                var bridgeInst = bridgeT != null ? Prop<UnityEngine.Object>(bridgeT, null, "Instance") : null;
                if (bridgeInst != null)
                {
                    Call(bridgeT, bridgeInst, "Disconnect");
                    UnityEngine.Object.DestroyImmediate(((Component)bridgeInst).gameObject);
                }

                LabFeatureFlags.ResetDefaults();

                if (_restoredOfflineChoice)
                {
                    var choice = Sp01Type("Sp01GuideCard").GetField("offlineChoice", BindingFlags.NonPublic | BindingFlags.Static);
                    choice?.SetValue(null, _priorOfflineChoice);
                    _restoredOfflineChoice = false;
                }

                var projectsT = PlayModeTestHelpers.FindTypeByName("Sp01Projects");
                if (projectsT != null && !Prop<bool>(projectsT, null, "Home"))
                    Call(projectsT, null, "Open", "home");
                else
                    SceneManager.LoadSceneAsync("Assets/Scenes/SP01_Studio.unity", LoadSceneMode.Single);

                yield return WaitFrames(4);

                string rootDir = Path.Combine(SceneEditStateStore.DefaultFolder(), "Projects");
                foreach (var id in _createdProjects)
                {
                    string dir = Path.Combine(rootDir, id);
                    if (projectsT != null && Directory.Exists(dir)) Call(projectsT, null, "Archive", id);
                }
                _createdProjects.Clear();
            }
            finally { LogAssert.ignoreFailingMessages = prev; }
        }

        [UnityTest]
        public IEnumerator CoreFlow_WelcomeSettingsIdeaEditTakeReviewDeskExportOnSiteDeliverBar_Passes()
        {
            var prev = LogAssert.ignoreFailingMessages;
            LogAssert.ignoreFailingMessages = true;
            try
            {
                // 1. Welcome Home
                yield return SceneManager.LoadSceneAsync("Assets/Scenes/SP01_Studio.unity", LoadSceneMode.Single);
                yield return WaitFrames(8);

                var projectsT = Sp01Type("Sp01Projects");
                var chanT = Sp01Type("Sp01SpatialChannel");
                var cmdT = Sp01Type("Sp01CommandMap");
                var netPanelT = Sp01Type("Sp01NetworkPanel");
                var labPanelT = Sp01Type("Sp01LabPanel");
                var pointerT = Sp01Type("Sp01PointerInput");
                var worldItemT = Sp01Type("Sp01WorldItem");
                var rootT = Sp01Type("Sp01Root");
                var reviewBarT = Sp01Type("Sp01ReviewBar");
                var deskT = Sp01Type("Sp01EditDesk");
                var exportT = Sp01Type("Sp01ExportBridge");
                var onSiteT = Sp01Type("Sp01OnSite");
                var deliverT = Sp01Type("Sp01DeliverBar");

                Assert.IsTrue(Prop<bool>(projectsT, null, "Home"), "Must boot to Welcome Home");
                Assert.IsNotNull(GameObject.Find("ProjectPanel"));

                // 2. Settings (verify net & lab entries exist and open cleanly)
                var channel = UnityEngine.Object.FindAnyObjectByType(chanT);
                Assert.IsNotNull(channel);
                Call(chanT, channel, "HandleActionTap", "ACT_PROJECT_settings");
                yield return WaitFrames(3);
                var centerT = Sp01Type("V5SettingsCenter");
                var center = UnityEngine.Object.FindAnyObjectByType(centerT);
                Assert.IsNotNull(center, "Home settings must open the shared V5 settings center");
                Assert.IsTrue(Prop<bool>(centerT, center, "IsOpen"), "V5 settings center must be open");

                Call(chanT, channel, "HandleActionTap", "ACT_PROJECT_net");
                yield return WaitFrames(2);
                var netPanel = UnityEngine.Object.FindAnyObjectByType(netPanelT, FindObjectsInactive.Include);
                Assert.IsTrue(netPanel != null && Prop<bool>(netPanelT, netPanel, "IsOpen"), "Settings net entry should open Sp01NetworkPanel");
                Call(netPanelT, netPanel, "SetOpen", false);

                Call(chanT, channel, "HandleActionTap", "ACT_PROJECT_lab");
                yield return WaitFrames(2);
                var labPanel = UnityEngine.Object.FindAnyObjectByType(labPanelT, FindObjectsInactive.Include);
                Assert.IsTrue(labPanel != null && Prop<bool>(labPanelT, labPanel, "IsOpen"), "Settings lab entry should open Sp01LabPanel");
                Call(labPanelT, labPanel, "SetOpen", false);

                Call(chanT, channel, "HandleActionTap", "ACT_PROJECT_back");

                // 3. Open Idea project (spawns Deck + Sp01WorldItem entities)
                Call(chanT, channel, "HandleActionTap", "ACT_PROJECT_ideabus");
                yield return WaitFrames(12);
                Assert.IsFalse(Prop<bool>(projectsT, null, "Home"));
                Assert.IsTrue(Prop<bool>(projectsT, null, "Idea"));
                _createdProjects.Add(Prop<string>(projectsT, null, "CurrentId"));

                // Scene reload replaced Sp01SpatialChannel; re-bind live instance.
                channel = UnityEngine.Object.FindAnyObjectByType(chanT);
                Assert.IsNotNull(channel);

                // 4. Sandbox placement/edit & edge-clamp feedback
                var pointer = UnityEngine.Object.FindAnyObjectByType(pointerT);
                Assert.IsNotNull(pointer);
                var items = UnityEngine.Object.FindObjectsByType(worldItemT, FindObjectsInactive.Exclude);
                Assert.GreaterOrEqual(items.Length, 3);
                Component movableItem = null;
                foreach (Component c in items)
                {
                    if ((bool)worldItemT.GetProperty("Actor").GetValue(c)) { movableItem = c; break; }
                }
                if (movableItem == null) movableItem = (Component)items[0];

                Assert.IsTrue((bool)Call(pointerT, pointer, "BeginAt", movableItem.gameObject));
                Call(pointerT, pointer, "MoveToWorld", new Vector3(40f, movableItem.transform.position.y, 40f));
                var lastFeedback = (string)chanT.GetField("LastFeedback").GetValue(channel);
                Assert.AreEqual("已贴合桌沿边界", lastFeedback, "Dragging beyond table edge must report clamp feedback");
                Assert.Less(Mathf.Abs(movableItem.transform.position.x), 5f, "Object must remain clamped on table");
                Call(pointerT, pointer, "EndDrag");
                yield return WaitFrames(2);

                // 5. Start / Stop Take
                var root = Prop<UnityEngine.Object>(rootT, null, "Instance");
                Assert.IsNotNull(root);
                Call(chanT, channel, "HandleActionTap", "ACT_START");
                for (int i = 0; i < 6; i++)
                {
                    Call(rootT, root, "TickTakeAt", Time.time + i * 0.05f);
                    yield return null;
                }
                Call(chanT, channel, "HandleActionTap", "ACT_STOP");
                yield return WaitFrames(2);
                StringAssert.Contains("已保存", (string)chanT.GetField("LastFeedback").GetValue(channel));

                // 6. Review (Sp01ReviewBar & ACT_FILM_REVIEW route)
                Call(chanT, channel, "HandleActionTap", "ACT_REPLAY");
                yield return WaitFrames(3);
                var reviewBar = UnityEngine.Object.FindAnyObjectByType(reviewBarT, FindObjectsInactive.Include);
                Assert.IsNotNull(reviewBar);
                Assert.IsTrue(Prop<bool>(reviewBarT, reviewBar, "Visible"), "ACT_REPLAY must open Sp01ReviewBar");

                Call(chanT, channel, "HandleActionTap", "ACT_PLAY");
                yield return WaitFrames(2);
                Assert.IsTrue(Prop<bool>(reviewBarT, reviewBar, "Playing"));

                Call(chanT, channel, "HandleActionTap", "ACT_PAUSE");
                Assert.IsFalse(Prop<bool>(reviewBarT, reviewBar, "Playing"));

                Call(chanT, channel, "HandleActionTap", "ACT_EXITREVIEW");
                yield return WaitFrames(2);
                Assert.IsFalse(Prop<bool>(reviewBarT, reviewBar, "Visible"));

                string filmReviewMsg = (string)Call(cmdT, null, "Route", "ACT_FILM_REVIEW");
                Assert.IsNotEmpty(filmReviewMsg);
                // If a prior local video existed in PlayerPrefs, stop playback so FilmBusy does not block subsequent steps.
                var exCheck = UnityEngine.Object.FindAnyObjectByType(exportT);
                if (exCheck != null)
                {
                    var comp = exportT.GetField("comparison")?.GetValue(exCheck);
                    if (comp != null)
                    {
                        comp.GetType().GetMethod("Stop")?.Invoke(comp, null);
                        var vp = comp.GetType().GetField("videoPlayer")?.GetValue(comp);
                        var hideM = exportT.GetMethod("HideReview", BindingFlags.NonPublic | BindingFlags.Instance);
                        if (hideM != null && vp != null) hideM.Invoke(exCheck, new[] { vp });
                    }
                }

                // 7. EditDesk open/close
                Call(cmdT, null, "Route", "ACT_DESK");
                yield return WaitFrames(3);
                var desk = UnityEngine.Object.FindAnyObjectByType(deskT, FindObjectsInactive.Include);
                Assert.IsNotNull(desk);
                Assert.IsTrue(Prop<bool>(deskT, desk, "IsOpen"));
                Call(cmdT, null, "Route", "ACT_DESK_TAB_1");
                Call(cmdT, null, "Route", "ACT_DESK_CLOSE");
                yield return WaitFrames(2);
                Assert.IsFalse(Prop<bool>(deskT, desk, "IsOpen"));

                // 8. Export bridge check
                Call(cmdT, null, "Route", "ACT_EXPORT");
                yield return WaitFrames(2);
                var exportBridge = UnityEngine.Object.FindAnyObjectByType(exportT);
                Assert.IsNotNull(exportBridge);
                var report = Prop<List<string>>(exportT, exportBridge, "LastReport");
                Assert.Greater(report.Count, 0, "ExportAllDeliverables must emit artifact report lines");
                string exportRoot = Prop<string>(exportT, exportBridge, "ExportRoot");
                Assert.IsTrue(Directory.Exists(exportRoot), "Export directory must exist");

                // 9. 1:1 scale toggle (Sp01OnSite)
                var onSite = UnityEngine.Object.FindAnyObjectByType(onSiteT);
                Assert.IsNotNull(onSite);
                Call(cmdT, null, "Route", "ACT_ONSITE");
                yield return WaitFrames(2);
                Assert.IsTrue(Prop<bool>(onSiteT, onSite, "Inside"));
                Assert.IsTrue(Prop<bool>(rootT, root, "IsOneToOne"));

                Call(cmdT, null, "Route", "ACT_ONSITE");
                yield return WaitFrames(2);
                Assert.IsFalse(Prop<bool>(onSiteT, onSite, "Inside"));
                Assert.IsFalse(Prop<bool>(rootT, root, "IsOneToOne"));

                // 10. Studio Sp01DeliverBar net & lab panel open/close
                var railT = Sp01Type("Sp01ToolRail");
                var rail = UnityEngine.Object.FindAnyObjectByType(railT);
                if (rail != null && !Prop<bool>(railT, rail, "Collapsed"))
                    Call(chanT, channel, "HandleActionTap", "ACT_PANEL");
                yield return WaitFrames(3);
                var deliverBar = UnityEngine.Object.FindAnyObjectByType(deliverT);
                Assert.IsNotNull(deliverBar);
                // V5 replaces the old bar in Studio. Verify its fallback wiring and the live V5 panel.
                var legacy = (Transform)deliverT.GetField("m_Root", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(deliverBar);
                Assert.IsNotNull(legacy);
                var pieceT = Sp01Type("Sp01Piece");
                string Binding(Transform button)
                {
                    Assert.IsNotNull(button);
                    Assert.IsTrue(button.GetComponent<BoxCollider>().enabled);
                    return (string)pieceT.GetField("pieceId").GetValue(button.GetComponent(pieceT));
                }
                Assert.AreEqual("ACT_NET_TOGGLE", Binding(legacy.Find("Btn_ACT_NET_TOGGLE")));
                Assert.AreEqual("ACT_LAB_OPEN", Binding(legacy.Find("Btn_ACT_LAB_OPEN")));
                Assert.IsFalse(legacy.gameObject.activeInHierarchy, "V5 must not overlap the old bar");

                Call(cmdT, null, "Route", "ACT_V5_LAB");
                yield return WaitFrames(3);
                var entryT = Sp01Type("V5LabEntrances");
                var entry = UnityEngine.Object.FindAnyObjectByType(entryT);
                Assert.IsTrue(Prop<bool>(entryT, entry, "IsOpen"));
                var netButton = Prop<Transform>(entryT, entry, "UiRoot").Find("Btn_Net");
                Assert.IsTrue(netButton.gameObject.activeInHierarchy, "V5 lab network entry must be visible");
                Assert.AreEqual("ACT_V5_LAB_NET", Binding(netButton));
                Call(cmdT, null, "Route", Binding(netButton));
                yield return WaitFrames(2);
                netPanel = UnityEngine.Object.FindAnyObjectByType(netPanelT, FindObjectsInactive.Include);
                Assert.IsTrue(netPanel != null && Prop<bool>(netPanelT, netPanel, "IsOpen"));
                Call(cmdT, null, "Route", "ACT_NET_TOGGLE");
                Call(cmdT, null, "Route", "ACT_V5_LAB_CLOSE");
                yield return WaitFrames(2);
                Assert.IsFalse(Prop<bool>(entryT, entry, "IsOpen"));
                Assert.IsFalse(Prop<bool>(netPanelT, netPanel, "IsOpen"));

                Call(cmdT, null, "Route", "ACT_NET_TOGGLE");
                yield return WaitFrames(2);
                netPanel = UnityEngine.Object.FindAnyObjectByType(netPanelT, FindObjectsInactive.Include);
                Assert.IsTrue(netPanel != null && Prop<bool>(netPanelT, netPanel, "IsOpen"));
                Call(cmdT, null, "Route", "ACT_NET_TOGGLE");
                yield return WaitFrames(2);
                Assert.IsFalse(Prop<bool>(netPanelT, netPanel, "IsOpen"));

                Call(cmdT, null, "Route", "ACT_LAB_OPEN");
                yield return WaitFrames(2);
                labPanel = UnityEngine.Object.FindAnyObjectByType(labPanelT, FindObjectsInactive.Include);
                Assert.IsTrue(labPanel != null && Prop<bool>(labPanelT, labPanel, "IsOpen"));
                Call(cmdT, null, "Route", "ACT_LAB_CLOSE");
                yield return WaitFrames(2);
                Assert.IsFalse(Prop<bool>(labPanelT, labPanel, "IsOpen"));
            }
            finally { LogAssert.ignoreFailingMessages = prev; }
        }
    }
}
