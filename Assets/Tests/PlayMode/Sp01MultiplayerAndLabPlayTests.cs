using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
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
    public sealed class Sp01MultiplayerAndLabPlayTests
    {
        readonly List<UnityEngine.Object> _trackedObjects = new List<UnityEngine.Object>();
        readonly List<string> _createdFiles = new List<string>();
        readonly List<string> _createdProjects = new List<string>();
        readonly List<NetworkSession> _sessionsToClose = new List<NetworkSession>();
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

        static int AllocateFreeTcpPort()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return port;
        }

        static IEnumerator WaitFrames(int count)
        {
            for (int i = 0; i < count; i++) yield return null;
        }

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            var prev = LogAssert.ignoreFailingMessages;
            LogAssert.ignoreFailingMessages = true;
            try
            {
                var choice = Sp01Type("Sp01GuideCard").GetField("offlineChoice", BindingFlags.NonPublic | BindingFlags.Static);
                if (choice != null)
                {
                    _priorOfflineChoice = choice.GetValue(null);
                    choice.SetValue(null, true);
                    _restoredOfflineChoice = true;
                }
                LabFeatureFlags.ResetDefaults();
            }
            finally { LogAssert.ignoreFailingMessages = prev; }
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            var prev = LogAssert.ignoreFailingMessages;
            LogAssert.ignoreFailingMessages = true;
            try
            {
                RemoteActorSync.OverrideTransformResolver = null;

                for (int i = 0; i < _sessionsToClose.Count; i++)
                {
                    try { _sessionsToClose[i]?.Disconnect(); } catch { }
                }
                _sessionsToClose.Clear();

                var bridgeT = PlayModeTestHelpers.FindTypeByName("Sp01NetworkBridge");
                var bridgeInst = bridgeT != null ? Prop<UnityEngine.Object>(bridgeT, null, "Instance") : null;
                if (bridgeInst != null)
                {
                    Call(bridgeT, bridgeInst, "Disconnect");
                    UnityEngine.Object.DestroyImmediate(((Component)bridgeInst).gameObject);
                }

                var labT = PlayModeTestHelpers.FindTypeByName("Sp01AudienceLab");
                var labInst = labT != null ? UnityEngine.Object.FindAnyObjectByType(labT, FindObjectsInactive.Include) : null;
                if (labInst != null)
                {
                    if (Prop<bool>(labT, labInst, "IsReviewActive"))
                        Call(labT, labInst, "StopAudienceReview", false);
                    Call(labT, labInst, "ClearHotspots");
                }

                var netPanelT = PlayModeTestHelpers.FindTypeByName("Sp01NetworkPanel");
                var netPanel = netPanelT != null ? UnityEngine.Object.FindAnyObjectByType(netPanelT, FindObjectsInactive.Include) : null;
                if (netPanel != null) Call(netPanelT, netPanel, "SetOpen", false);

                var labPanelT = PlayModeTestHelpers.FindTypeByName("Sp01LabPanel");
                var labPanel = labPanelT != null ? UnityEngine.Object.FindAnyObjectByType(labPanelT, FindObjectsInactive.Include) : null;
                if (labPanel != null) Call(labPanelT, labPanel, "SetOpen", false);

                for (int i = _trackedObjects.Count - 1; i >= 0; i--)
                {
                    if (_trackedObjects[i] != null) UnityEngine.Object.DestroyImmediate(_trackedObjects[i]);
                }
                _trackedObjects.Clear();

                for (int i = 0; i < _createdFiles.Count; i++)
                {
                    if (!string.IsNullOrEmpty(_createdFiles[i]) && File.Exists(_createdFiles[i]))
                        File.Delete(_createdFiles[i]);
                }
                _createdFiles.Clear();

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

                string root = Path.Combine(SceneEditStateStore.DefaultFolder(), "Projects");
                foreach (var id in _createdProjects)
                {
                    string dir = Path.Combine(root, id);
                    if (projectsT != null && Directory.Exists(dir)) Call(projectsT, null, "Archive", id);
                }
                _createdProjects.Clear();
            }
            finally { LogAssert.ignoreFailingMessages = prev; }
        }

        [Test]
        public void LabFeatureFlags_DefaultsFalse_AndPersistsViaPlayerPrefs()
        {
            LabFeatureFlags.ResetDefaults();
            LabFeatureFlags.Load();

            Assert.IsFalse(LabFeatureFlags.MrLabEnabled);
            Assert.IsFalse(LabFeatureFlags.OnlineGenLabEnabled);
            Assert.IsFalse(LabFeatureFlags.MultiplayerLabEnabled);
            Assert.IsFalse(LabFeatureFlags.OfflineDemo);
            Assert.IsFalse(LabFeatureFlags.LabsConfirmed);

            LabFeatureFlags.SetMrLabEnabled(true);
            LabFeatureFlags.SetOnlineGenLabEnabled(true);
            LabFeatureFlags.SetMultiplayerLabEnabled(true);
            LabFeatureFlags.SetOfflineDemo(true);
            LabFeatureFlags.SetLabsConfirmed(true);

            Assert.AreEqual(1, PlayerPrefs.GetInt("labs.mr", 0));
            Assert.AreEqual(1, PlayerPrefs.GetInt("labs.onlineGen", 0));
            Assert.AreEqual(1, PlayerPrefs.GetInt("labs.multiplayer", 0));
            Assert.AreEqual(1, PlayerPrefs.GetInt("labs.offline", 0));
            Assert.AreEqual(1, PlayerPrefs.GetInt("labs.confirmed", 0));

            LabFeatureFlags.Load();
            Assert.IsTrue(LabFeatureFlags.MrLabEnabled);
            Assert.IsTrue(LabFeatureFlags.OnlineGenLabEnabled);
            Assert.IsTrue(LabFeatureFlags.MultiplayerLabEnabled);
            Assert.IsTrue(LabFeatureFlags.OfflineDemo);
            Assert.IsTrue(LabFeatureFlags.LabsConfirmed);

            LabFeatureFlags.ResetDefaults();
            LabFeatureFlags.Load();
            Assert.IsFalse(LabFeatureFlags.MrLabEnabled);
            Assert.IsFalse(LabFeatureFlags.OnlineGenLabEnabled);
            Assert.IsFalse(LabFeatureFlags.MultiplayerLabEnabled);
            Assert.IsFalse(LabFeatureFlags.OfflineDemo);
            Assert.IsFalse(LabFeatureFlags.LabsConfirmed);
        }

        [UnityTest]
        public IEnumerator Multiplayer_LoopbackHandshake_SceneIdSp01_AndProxyIsolation()
        {
            var prev = LogAssert.ignoreFailingMessages;
            LogAssert.ignoreFailingMessages = true;
            try
            {
                int port = AllocateFreeTcpPort();

                var hostGo = new GameObject("TestHostCtrl");
                _trackedObjects.Add(hostGo);
                var hostCtrl = hostGo.AddComponent<NetworkSessionController>();
                hostCtrl.Port = port;
                hostCtrl.Session.SceneId = "SP01";
                Assert.AreEqual("SP01", hostCtrl.Session.SceneId);

                var clientGo = new GameObject("TestClientCtrl");
                _trackedObjects.Add(clientGo);
                var clientCtrl = clientGo.AddComponent<NetworkSessionController>();
                clientCtrl.Port = port;
                clientCtrl.Session.SceneId = "SP01";

                var hostLocalActor = new GameObject("HostLocalActorProxy").transform;
                _trackedObjects.Add(hostLocalActor.gameObject);
                hostLocalActor.position = new Vector3(9f, 0f, 9f);

                var clientProxyActor = new GameObject("ClientSyncedActorProxy").transform;
                _trackedObjects.Add(clientProxyActor.gameObject);
                clientProxyActor.position = Vector3.zero;

                RemoteActorSync.OverrideTransformResolver = key =>
                    key == "proxylead" ? clientProxyActor : null;

                string joinedRole = null;
                CameraSyncData syncedCam = null;
                CommentData syncedComment = null;
                hostCtrl.Session.OnClientJoined += (_, role) => joinedRole = role;
                clientCtrl.Session.OnCameraSyncReceived += cam => syncedCam = cam;
                hostCtrl.Session.OnCommentReceived += c => syncedComment = c;

                Assert.IsTrue(hostCtrl.StartHost(), "Host must bind loopback port");
                Assert.AreEqual(NetworkSession.SessionState.Hosting, hostCtrl.Session.State);
                Assert.IsTrue(clientCtrl.Join("127.0.0.1", ParticipantRole.Observer), "Observer client must start connect");

                float deadline = Time.realtimeSinceStartup + 4f;
                while (Time.realtimeSinceStartup < deadline &&
                       (clientCtrl.Session.State != NetworkSession.SessionState.Connected || joinedRole == null))
                {
                    hostCtrl.TickNow();
                    clientCtrl.TickNow();
                    yield return null;
                }

                Assert.AreEqual(NetworkSession.SessionState.Connected, clientCtrl.Session.State, "Client must complete handshake");
                Assert.AreEqual("Observer", joinedRole);
                Assert.AreEqual("SP01", hostCtrl.Session.SceneId);

                hostCtrl.Session.BroadcastCamera(1, new Vector3(0.4f, 0.8f, -1.2f), Quaternion.Euler(0f, 30f, 0f), 42f);
                hostCtrl.Session.BroadcastSceneEdit(new SceneEditData
                {
                    actorId = "proxy.lead",
                    px = 1.25f,
                    py = 0.50f,
                    pz = -0.75f,
                    rx = 0f, ry = 0f, rz = 0f, rw = 1f,
                    fullRotation = true,
                    revision = 1,
                    actionTag = "loopback_proxy"
                });
                clientCtrl.Session.SendComment("推进一点", "SP01-S01");

                deadline = Time.realtimeSinceStartup + 3f;
                while (Time.realtimeSinceStartup < deadline &&
                       (syncedCam == null || syncedComment == null || clientCtrl.LastApplyCount == 0))
                {
                    hostCtrl.TickNow();
                    clientCtrl.TickNow();
                    yield return null;
                }

                Assert.IsNotNull(syncedCam, "Client should receive CameraSync");
                Assert.AreEqual(1, syncedCam.shotIndex);
                Assert.AreEqual(42f, syncedCam.fov, 0.01f);

                Assert.IsNotNull(syncedComment, "Host should receive Observer comment");
                Assert.AreEqual("推进一点", syncedComment.text);

                Assert.AreEqual(1, clientCtrl.LastApplyCount, "Client should route SceneEdit through OverrideTransformResolver");
                Assert.That(Vector3.Distance(clientProxyActor.position, new Vector3(1.25f, 0.50f, -0.75f)), Is.LessThan(0.001f));
                Assert.That(Vector3.Distance(hostLocalActor.position, new Vector3(9f, 0f, 9f)), Is.LessThan(0.001f),
                    "Host local transform must remain isolated from Client proxy writes");

                clientCtrl.Disconnect();
                hostCtrl.Disconnect();
            }
            finally { LogAssert.ignoreFailingMessages = prev; }
        }

        [UnityTest]
        public IEnumerator Sp01NetworkBridge_DontDestroySurvival_ScaleConversion_AndRolePermissions()
        {
            var prev = LogAssert.ignoreFailingMessages;
            LogAssert.ignoreFailingMessages = true;
            try
            {
                yield return SceneManager.LoadSceneAsync("Assets/Scenes/SP01_Studio.unity", LoadSceneMode.Single);
                yield return WaitFrames(8);

                var bridgeT = Sp01Type("Sp01NetworkBridge");
                var projectsT = Sp01Type("Sp01Projects");
                var registryT = Sp01Type("Sp01EntityRegistry");
                var scaleRigT = Sp01Type("ScaleRig");
                var chanT = Sp01Type("Sp01SpatialChannel");

                var bridge = Call(bridgeT, null, "Ensure");
                Assert.IsNotNull(bridge);
                Assert.AreEqual("SP01", Prop<NetworkSession>(bridgeT, bridge, "Session").SceneId);

                int port = AllocateFreeTcpPort();
                Assert.IsTrue((bool)Call(bridgeT, bridge, "StartHost", port));
                Assert.IsTrue(Prop<bool>(bridgeT, bridge, "CanWriteDirectorAuthority"));
                Assert.IsFalse(Prop<bool>(bridgeT, bridge, "IsReadOnlyParticipant"));

                // DontDestroyOnLoad survival across project open / scene reload
                var channel = UnityEngine.Object.FindAnyObjectByType(chanT);
                Assert.IsNotNull(channel);
                Call(chanT, channel, "HandleActionTap", "ACT_PROJECT_ideabus");
                yield return WaitFrames(10);
                _createdProjects.Add(Prop<string>(projectsT, null, "CurrentId"));

                var survivedBridge = Prop<UnityEngine.Object>(bridgeT, null, "Instance");
                Assert.AreSame(bridge, survivedBridge, "Sp01NetworkBridge must survive scene reload via DontDestroyOnLoad");
                Assert.IsTrue(Prop<bool>(bridgeT, bridge, "IsLive"), "Active session must stay live after scene reload");
                Assert.IsTrue((bool)Call(bridgeT, bridge, "BroadcastCameraNow"), "Director host must still broadcast camera after rebind");
                Assert.IsTrue((bool)Call(bridgeT, bridge, "BroadcastPassportNow", "SP01-S01"));

                // Coordinate conversion ToBase / FromBase across 1:20 (1.25) vs 1:1 (3.8)
                var scaleRig = UnityEngine.Object.FindAnyObjectByType(scaleRigT);
                Assert.IsNotNull(scaleRig);
                var stage = Prop<Transform>(registryT, null, "Stage");
                Assert.IsNotNull(stage);
                var sampleWorld = new Vector3(0.24f, 0.12f, -0.18f);
                Call(scaleRigT, scaleRig, "ApplyInstant", false);
                float sandboxScale = stage.localScale.x;
                Assert.AreEqual(1.25f, sandboxScale, 0.05f);
                Vector3 baseAtSandbox = (Vector3)Call(registryT, null, "ToBase", sampleWorld);
                Vector3 roundtripSandbox = (Vector3)Call(registryT, null, "FromBase", baseAtSandbox);
                Assert.That(Vector3.Distance(sampleWorld, roundtripSandbox), Is.LessThan(0.002f));
                Vector3 localAtSandbox = stage.InverseTransformPoint(roundtripSandbox);

                Call(scaleRigT, scaleRig, "ApplyInstant", true);
                float oneToOneScale = stage.localScale.x;
                Assert.Greater(oneToOneScale, 3.0f, "1:1 mode must scale Stage to ~3.8x");
                Vector3 worldAtOneToOne = (Vector3)Call(registryT, null, "FromBase", baseAtSandbox);
                Vector3 baseFromOneToOne = (Vector3)Call(registryT, null, "ToBase", worldAtOneToOne);
                Vector3 localAtOneToOne = stage.InverseTransformPoint(worldAtOneToOne);
                Assert.That(Vector3.Distance(baseAtSandbox, baseFromOneToOne), Is.LessThan(0.002f));
                Assert.That(Vector3.Distance(worldAtOneToOne, roundtripSandbox), Is.LessThan(0.002f),
                    "ToBase/FromBase must keep base-meter coordinates invariant across 1:20 and 1:1");
                Assert.That(Vector3.Distance(localAtOneToOne, localAtSandbox), Is.GreaterThan(0.05f),
                    "Stage-local coordinates must shift proportionally by BaseScale / stageScale across 1:20 vs 1:1");
                Call(scaleRigT, scaleRig, "ApplyInstant", false);

                // Observer role enforcement on second loopback session
                var observer = new NetworkSession { SceneId = "SP01" };
                _sessionsToClose.Add(observer);
                CommentData observerCommentSeenByHost = null;
                Prop<NetworkSession>(bridgeT, bridge, "Session").OnCommentReceived += c => observerCommentSeenByHost = c;

                observer.Connect("127.0.0.1", port, ParticipantRole.Observer, "QAObserver");
                float deadline = Time.realtimeSinceStartup + 4f;
                var ctrl = Prop<NetworkSessionController>(bridgeT, bridge, "Controller");
                while (Time.realtimeSinceStartup < deadline && observer.State != NetworkSession.SessionState.Connected)
                {
                    ctrl.TickNow();
                    observer.Tick();
                    yield return null;
                }
                Assert.AreEqual(NetworkSession.SessionState.Connected, observer.State);

                // Separate client bridge-role check: Observer cannot write Director authority or sync actors,
                // while preset comments are delivered to Host.
                observer.SendComment("动作慢半拍", "SP01-S01");
                deadline = Time.realtimeSinceStartup + 2.5f;
                while (Time.realtimeSinceStartup < deadline && observerCommentSeenByHost == null)
                {
                    ctrl.TickNow();
                    observer.Tick();
                    yield return null;
                }
                Assert.IsNotNull(observerCommentSeenByHost);
                Assert.AreEqual("动作慢半拍", observerCommentSeenByHost.text);

                // Verify Sp01NetworkBridge rejects Director/Actor writes when connected as Observer
                Call(bridgeT, bridge, "Disconnect");
                yield return null;
                int port2 = AllocateFreeTcpPort();
                var separateHost = new NetworkSession { SceneId = "SP01" };
                _sessionsToClose.Add(separateHost);
                separateHost.StartHost(port2, ParticipantRole.Director);
                Assert.IsTrue((bool)Call(bridgeT, bridge, "Join", "127.0.0.1", port2, (ParticipantRole?)ParticipantRole.Observer));
                deadline = Time.realtimeSinceStartup + 4f;
                while (Time.realtimeSinceStartup < deadline &&
                       Prop<NetworkSession>(bridgeT, bridge, "Session").State != NetworkSession.SessionState.Connected)
                {
                    separateHost.Tick();
                    ctrl.TickNow();
                    yield return null;
                }
                Assert.IsTrue(Prop<bool>(bridgeT, bridge, "IsReadOnlyParticipant"));
                Assert.IsFalse(Prop<bool>(bridgeT, bridge, "CanWriteDirectorAuthority"));
                Assert.IsFalse(Prop<bool>(bridgeT, bridge, "CanSyncActor"));
                Assert.IsFalse((bool)Call(bridgeT, bridge, "BroadcastCameraNow"));
                StringAssert.Contains("权限拦截", Prop<string>(bridgeT, bridge, "LastReceipt"));
                Assert.IsFalse((bool)Call(bridgeT, bridge, "BroadcastActorPoseNow", "actor.lead", "test"));
                StringAssert.Contains("权限拦截", Prop<string>(bridgeT, bridge, "LastReceipt"));
                Assert.IsTrue((bool)Call(bridgeT, bridge, "SendPresetComment", 0));

                // Host-side Observer rejection: even if raw SceneEdit / ActorPose packets are sent directly via NetworkSession,
                // NetworkSession.Dispatch drops them on the Host without applying or forwarding.
                bool hostSawObserverEdit = false;
                bool hostSawObserverPose = false;
                CommentData fenceComment = null;
                separateHost.OnSceneEditReceived += _ => hostSawObserverEdit = true;
                separateHost.OnActorPoseReceived += _ => hostSawObserverPose = true;
                separateHost.OnCommentReceived += c => fenceComment = c;

                var obsSession = Prop<NetworkSession>(bridgeT, bridge, "Session");
                obsSession.BroadcastSceneEdit(new SceneEditData
                {
                    actorId = "actor.lead", px = 9.9f, py = 0.5f, pz = 9.9f,
                    rx = 0f, ry = 0f, rz = 0f, rw = 1f, fullRotation = true, revision = 99
                });
                obsSession.BroadcastActorPose(new ActorPoseData
                {
                    actorId = "actor.lead", px = 8.8f, py = 0.5f, pz = 8.8f,
                    rx = 0f, ry = 0f, rz = 0f, rw = 1f, sequence = 99
                });
                obsSession.SendComment("fence", "SP01-S01");

                deadline = Time.realtimeSinceStartup + 2.5f;
                while (Time.realtimeSinceStartup < deadline && fenceComment == null)
                {
                    separateHost.Tick();
                    ctrl.TickNow();
                    yield return null;
                }
                Assert.IsNotNull(fenceComment, "Comment fence must arrive on Host");
                Assert.IsFalse(hostSawObserverEdit, "Host must drop raw SceneEdit from Observer");
                Assert.IsFalse(hostSawObserverPose, "Host must drop raw ActorPose from Observer");

                observer.Disconnect();
                separateHost.Disconnect();
                Call(bridgeT, bridge, "Disconnect");
            }
            finally { LogAssert.ignoreFailingMessages = prev; }
        }

        [UnityTest]
        public IEnumerator AudienceLab_10HzRayThroughGlass_HotspotsColliderFree_JsonReport_AndCaptureIsolation()
        {
            var prev = LogAssert.ignoreFailingMessages;
            LogAssert.ignoreFailingMessages = true;
            try
            {
                yield return SceneManager.LoadSceneAsync("Assets/Scenes/SP01_Studio.unity", LoadSceneMode.Single);
                yield return WaitFrames(8);

                var chanT = Sp01Type("Sp01SpatialChannel");
                var projectsT = Sp01Type("Sp01Projects");
                var labT = Sp01Type("Sp01AudienceLab");
                var labPanelT = Sp01Type("Sp01LabPanel");
                var netPanelT = Sp01Type("Sp01NetworkPanel");
                var isoT = Sp01Type("Sp01CaptureIsolation");
                var pieceT = Sp01Type("Sp01Piece");

                var channel = UnityEngine.Object.FindAnyObjectByType(chanT);
                Call(chanT, channel, "HandleActionTap", "ACT_PROJECT_ideabus");
                yield return WaitFrames(10);
                _createdProjects.Add(Prop<string>(projectsT, null, "CurrentId"));

                // Spawn isolated raycast targets far from room geometry:
                // 1) Layer 5 UI blocker (must be skipped)
                // 2) Transparent glass pane without Sp01Piece (must pass through)
                // 3) Primary actor.lead target behind glass
                // 4) Secondary prop.bag target
                var origin = new Vector3(0f, 3.2f, -3.0f);

                var uiBlocker = GameObject.CreatePrimitive(PrimitiveType.Cube);
                _trackedObjects.Add(uiBlocker);
                uiBlocker.name = "TestUiBlocker";
                uiBlocker.layer = 5;
                uiBlocker.transform.position = origin + Vector3.forward * 0.5f;

                var glassPane = GameObject.CreatePrimitive(PrimitiveType.Cube);
                _trackedObjects.Add(glassPane);
                glassPane.name = "TestWindowGlass";
                glassPane.transform.position = origin + Vector3.forward * 1.0f;
                var glassMat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                _trackedObjects.Add(glassMat);
                glassMat.renderQueue = 3000;
                if (glassMat.HasProperty("_BaseColor")) glassMat.SetColor("_BaseColor", new Color(1f, 1f, 1f, 0.1f));
                glassPane.GetComponent<MeshRenderer>().sharedMaterial = glassMat;

                var actorTarget = GameObject.CreatePrimitive(PrimitiveType.Cube);
                _trackedObjects.Add(actorTarget);
                actorTarget.name = "TestLeadTarget";
                actorTarget.transform.position = origin + Vector3.forward * 2.0f;
                var actorPiece = actorTarget.AddComponent(pieceT);
                pieceT.GetField("pieceId").SetValue(actorPiece, "actor.lead");

                var propTarget = GameObject.CreatePrimitive(PrimitiveType.Cube);
                _trackedObjects.Add(propTarget);
                propTarget.name = "TestPropTarget";
                propTarget.transform.position = origin + Vector3.right * 2.0f + Vector3.forward * 2.0f;
                var propMarker = propTarget.AddComponent<SemanticMarker>();
                propMarker.markerId = "prop.bag";

                Physics.SyncTransforms();
                yield return new WaitForFixedUpdate();

                var lab = Call(labT, null, "Ensure");
                Assert.IsNotNull(lab);
                Call(labT, lab, "StartAudienceReview", "actor.lead");
                Assert.IsTrue(Prop<bool>(labT, lab, "IsReviewActive"));

                var stepMethod = labT.GetMethod("StepSample", BindingFlags.Public | BindingFlags.Instance);
                Assert.IsNotNull(stepMethod);

                Ray rayToActor = new Ray(origin, (actorTarget.transform.position - origin).normalized);
                Ray rayToProp = new Ray(origin, (propTarget.transform.position - origin).normalized);

                for (int i = 0; i <= 10; i++)
                {
                    float t = i * 0.1f;
                    Ray r = i < 7 ? rayToActor : rayToProp;
                    stepMethod.Invoke(lab, new object[] { t, (Ray?)r });
                }

                var report = Call(labT, lab, "StopAudienceReview", true);
                Assert.IsNotNull(report);
                Assert.IsFalse(Prop<bool>(labT, lab, "IsReviewActive"));

                var reportT = report.GetType();
                int sampleCount = (int)reportT.GetField("sampleCount").GetValue(report);
                float primaryShare = (float)reportT.GetField("primaryFocusShare").GetValue(report);
                string savedPath = (string)reportT.GetField("savedJsonPath").GetValue(report);
                var hotspots = (IList)reportT.GetField("hotspots").GetValue(report);

                Assert.GreaterOrEqual(sampleCount, 11);
                Assert.Greater(primaryShare, 0.45f, "Lead actor behind glass/UI should capture majority gaze share");
                Assert.GreaterOrEqual(hotspots.Count, 2, "Report should rank both lead actor and secondary prop");
                Assert.IsNotEmpty(savedPath);
                Assert.IsTrue(File.Exists(savedPath), "Audience report JSON should be written to disk");
                _createdFiles.Add(savedPath);
                StringAssert.Contains("actor.lead", File.ReadAllText(savedPath));

                var hotspotsRoot = GameObject.Find("Sp01AudienceHotspots");
                Assert.IsNotNull(hotspotsRoot, "Hotspot badges root must be created");
                Assert.Greater(hotspotsRoot.transform.childCount, 0);
                Assert.AreEqual(0, hotspotsRoot.GetComponentsInChildren<Collider>(true).Length,
                    "Audience hotspot badges must remain collider-free");

                // Mutual exclusion + Sp01CaptureIsolation.Hide/Restore over Sp01NetworkPanel, Sp01LabPanel, and Sp01AudienceLab HUD
                var netPanel = Call(netPanelT, null, "Ensure");
                var labPanel = Call(labPanelT, null, "Ensure");
                Call(netPanelT, netPanel, "SetOpen", true);
                Call(labT, lab, "StartAudienceReview", "actor.lead");
                yield return WaitFrames(2);

                var netRoot = GameObject.Find("Sp01NetworkPanel");
                var hudRoot = GameObject.Find("Sp01AudienceLab");
                Assert.IsTrue(netRoot != null && netRoot.activeInHierarchy, "Sp01NetworkPanel must be active when open");
                Assert.IsTrue(hudRoot != null && hudRoot.activeInHierarchy, "Sp01AudienceLab HUD must be active during review");

                using ((IDisposable)Call(isoT, null, "Hide", new object[] { null }))
                {
                    Assert.IsTrue(Prop<bool>(isoT, null, "Suppressed"));
                    yield return null;
                    Assert.IsFalse(netRoot.activeInHierarchy, "Sp01NetworkPanel must hide under capture isolation");
                    Assert.IsFalse(hudRoot.activeInHierarchy, "Sp01AudienceLab HUD must hide under capture isolation");
                }
                Assert.IsFalse(Prop<bool>(isoT, null, "Suppressed"));
                yield return null;
                Assert.IsTrue(netRoot.activeInHierarchy, "Sp01NetworkPanel must restore after capture isolation");
                Assert.IsTrue(hudRoot.activeInHierarchy, "Sp01AudienceLab HUD must restore after capture isolation");

                // Opening Sp01LabPanel mutually excludes Sp01NetworkPanel
                Call(labPanelT, labPanel, "SetOpen", true);
                yield return WaitFrames(2);
                var labRoot = GameObject.Find("Sp01LabPanel");
                Assert.IsFalse(Prop<bool>(netPanelT, netPanel, "IsOpen"), "Opening Sp01LabPanel must close Sp01NetworkPanel");
                Assert.IsFalse(netRoot.activeInHierarchy, "Sp01NetworkPanel root must hide on mutual exclusion");
                Assert.IsTrue(labRoot != null && labRoot.activeInHierarchy, "Sp01LabPanel must be active when open");

                using ((IDisposable)Call(isoT, null, "Hide", new object[] { null }))
                {
                    Assert.IsTrue(Prop<bool>(isoT, null, "Suppressed"));
                    yield return null;
                    Assert.IsFalse(labRoot.activeInHierarchy, "Sp01LabPanel must hide under capture isolation");
                    Assert.IsFalse(hudRoot.activeInHierarchy, "Sp01AudienceLab HUD must hide under capture isolation");
                }
                Assert.IsFalse(Prop<bool>(isoT, null, "Suppressed"));
                yield return null;
                Assert.IsTrue(labRoot.activeInHierarchy, "Sp01LabPanel must restore after capture isolation");
                Assert.IsTrue(hudRoot.activeInHierarchy, "Sp01AudienceLab HUD must restore after capture isolation");

                Call(labT, lab, "StopAudienceReview", false);
                Call(netPanelT, netPanel, "SetOpen", false);
                Call(labPanelT, labPanel, "SetOpen", false);
            }
            finally { LogAssert.ignoreFailingMessages = prev; }
        }
    }
}
