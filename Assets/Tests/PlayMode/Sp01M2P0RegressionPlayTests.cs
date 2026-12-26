using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using NUnit.Framework;
using ShotField.Core;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ShotField.Tests.PlayMode
{
    [TestFixture]
    public sealed class Sp01M2P0RegressionPlayTests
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
            (T)t.GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance).GetValue(target);

        static object Call(Type t, object target, string name, params object[] args) =>
            t.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance).Invoke(target, args);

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
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            var prev = LogAssert.ignoreFailingMessages;
            LogAssert.ignoreFailingMessages = true;
            try
            {
                var rootT = PlayModeTestHelpers.FindTypeByName("Sp01Root");
                var root = rootT != null ? Prop<UnityEngine.Object>(rootT, null, "Instance") : null;
                var railT = PlayModeTestHelpers.FindTypeByName("Sp01ToolRail");
                var recProp = railT?.GetProperty("Recording", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                if (recProp != null && (bool)recProp.GetValue(null) && root != null)
                    Call(rootT, root, "StopTake");

                var dirT = PlayModeTestHelpers.FindTypeByName("Sp01TakeDirector");
                var dir = dirT != null ? UnityEngine.Object.FindAnyObjectByType(dirT, FindObjectsInactive.Include) : null;
                if (dir != null && Prop<bool>(dirT, dir, "IsReplaying"))
                    Call(dirT, dir, "StopPlayback");

                var onSiteT = PlayModeTestHelpers.FindTypeByName("Sp01OnSite");
                var onSite = onSiteT != null ? UnityEngine.Object.FindAnyObjectByType(onSiteT, FindObjectsInactive.Include) : null;
                if (onSite != null && Prop<bool>(onSiteT, onSite, "Inside"))
                    Call(onSiteT, onSite, "Exit");

                var hostT = PlayModeTestHelpers.FindTypeByName("Sp01WorkspaceHost");
                var host = hostT != null ? UnityEngine.Object.FindAnyObjectByType(hostT, FindObjectsInactive.Include) : null;
                if (host != null && Prop<bool>(hostT, host, "Ready"))
                    hostT.GetMethod("SetMode", new[] { typeof(string) })?.Invoke(host, new object[] { "scene" });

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

                float homeDeadline = Time.realtimeSinceStartup + 5f;
                while (projectsT != null && !Prop<bool>(projectsT, null, "Home") && Time.realtimeSinceStartup < homeDeadline)
                    yield return null;
                yield return WaitFrames(6);

                string rootDir = Path.Combine(SceneEditStateStore.DefaultFolder(), "Projects");
                foreach (var id in _createdProjects)
                {
                    string dirPath = Path.Combine(rootDir, id);
                    if (projectsT != null && Directory.Exists(dirPath)) Call(projectsT, null, "Archive", id);
                }
                _createdProjects.Clear();
            }
            finally { LogAssert.ignoreFailingMessages = prev; }
        }

        [UnityTest]
        public IEnumerator P0_IdeaSeed_ConfirmMode_And_Cancel_DoNotStall25s()
        {
            var prev = LogAssert.ignoreFailingMessages;
            LogAssert.ignoreFailingMessages = true;
            try
            {
                yield return SceneManager.LoadSceneAsync("Assets/Scenes/SP01_Studio.unity", LoadSceneMode.Single);
                yield return WaitFrames(6);

                var chanT = Sp01Type("Sp01SpatialChannel");
                var projectsT = Sp01Type("Sp01Projects");
                var bridgeT = Sp01Type("Sp01AiBridge");
                var stageT = Sp01Type("Sp01ProjectStage");
                var itemT = Sp01Type("Sp01WorldItem");

                var channel = UnityEngine.Object.FindAnyObjectByType(chanT);
                Call(chanT, channel, "HandleActionTap", "ACT_PROJECT_ideabus");
                yield return WaitFrames(8);

                string projId = Prop<string>(projectsT, null, "CurrentId");
                _createdProjects.Add(projId);

                // Clear spawned items and run SeedIdeaWorld with ConfirmMode = true; must finish fast (<2s), not stall 25s.
                foreach (Component item in UnityEngine.Object.FindObjectsByType(itemT, FindObjectsInactive.Include))
                    UnityEngine.Object.DestroyImmediate(item.gameObject);

                var bridge = UnityEngine.Object.FindAnyObjectByType(bridgeT);
                var stage = UnityEngine.Object.FindAnyObjectByType(stageT);
                Assert.IsNotNull(bridge);
                Assert.IsNotNull(stage);
                bridgeT.GetField("lastProposal").SetValue(bridge, null);
                if (!Prop<bool>(bridgeT, bridge, "ConfirmMode"))
                    Call(bridgeT, bridge, "ToggleConfirmMode");
                Assert.IsTrue(Prop<bool>(bridgeT, bridge, "ConfirmMode"));

                float t0 = Time.realtimeSinceStartup;
                var seedRoutine = (IEnumerator)Call(stageT, stage, "SeedIdeaWorld");
                yield return ((MonoBehaviour)stage).StartCoroutine(seedRoutine);
                float elapsed = Time.realtimeSinceStartup - t0;

                Assert.Less(elapsed, 2.0f, $"SeedIdeaWorld stalled {elapsed:F2}s in ConfirmMode");
                Assert.IsFalse(Prop<bool>(stageT, stage, "IsSeedingIdea"));
                Assert.IsTrue(Prop<bool>(bridgeT, bridge, "HasPending"), "ConfirmMode should hold proposal in pending");
                Assert.IsNull(bridgeT.GetField("lastProposal").GetValue(bridge), "ConfirmMode must not auto-adopt lastProposal");
                Assert.GreaterOrEqual(UnityEngine.Object.FindObjectsByType(itemT, FindObjectsInactive.Exclude).Length, 3,
                    "Fallback scene must still seed promptly");

                // Also test CancelIdeaWait() exits immediately when Paused or invoked.
                Call(stageT, stage, "CancelIdeaWait");
                Assert.IsFalse(Prop<bool>(stageT, stage, "IsSeedingIdea"));
            }
            finally { LogAssert.ignoreFailingMessages = prev; }
        }

        [UnityTest]
        public IEnumerator P0_TutorialMode_CameraMode_KeepsTutorialHeaderVisible()
        {
            var prev = LogAssert.ignoreFailingMessages;
            LogAssert.ignoreFailingMessages = true;
            try
            {
                yield return SceneManager.LoadSceneAsync("Assets/Scenes/SP01_Studio.unity", LoadSceneMode.Single);
                yield return WaitFrames(6);

                var chanT = Sp01Type("Sp01SpatialChannel");
                var projectsT = Sp01Type("Sp01Projects");
                var sessionT = Sp01Type("Sp01Session");
                var hostT = Sp01Type("Sp01WorkspaceHost");

                var channel = UnityEngine.Object.FindAnyObjectByType(chanT);
                Call(chanT, channel, "HandleActionTap", "ACT_PROJECT_learn");
                yield return WaitFrames(8);

                _createdProjects.Add(Prop<string>(projectsT, null, "CurrentId"));
                channel = UnityEngine.Object.FindAnyObjectByType(chanT);

                // Enter Camera adjustment mode (Step 4).
                Call(chanT, channel, "HandleActionTap", "ACT_CUTB");
                yield return WaitFrames(3);

                var host = UnityEngine.Object.FindAnyObjectByType(hostT);
                Assert.AreEqual("Camera", Prop<object>(hostT, host, "Current").ToString());

                var panelGo = GameObject.Find("ProjectPanel");
                Assert.IsNotNull(panelGo, "Tutorial ProjectPanel must stay active during Mode.Camera");
                Assert.IsTrue(panelGo.activeInHierarchy, "Tutorial header must remain visible during Mode.Camera");
                Assert.IsNotNull(GameObject.Find("ProjectPanel/stepnext"), "Tutorial Next button must stay visible");
                Assert.IsNotNull(GameObject.Find("ProjectPanel/skip"), "Tutorial Skip button must stay visible");
                Assert.IsNotNull(GameObject.Find("ProjectPanel/home"), "Home button must stay visible");
            }
            finally { LogAssert.ignoreFailingMessages = prev; }
        }

        [UnityTest]
        public IEnumerator P0_Persistence_ReplayingGuard_DirtyCameraFlush_And_StableActorId()
        {
            var prev = LogAssert.ignoreFailingMessages;
            LogAssert.ignoreFailingMessages = true;
            try
            {
                yield return SceneManager.LoadSceneAsync("Assets/Scenes/SP01_Studio.unity", LoadSceneMode.Single);
                yield return WaitFrames(6);

                var chanT = Sp01Type("Sp01SpatialChannel");
                var projectsT = Sp01Type("Sp01Projects");
                var rootT = Sp01Type("Sp01Root");
                var perfT = Sp01Type("Sp01Performance");
                var itemT = Sp01Type("Sp01WorldItem");
                var dirT = Sp01Type("Sp01TakeDirector");
                var rigT = Sp01Type("Sp01ShotRig");

                var channel = UnityEngine.Object.FindAnyObjectByType(chanT);
                Call(chanT, channel, "HandleActionTap", "ACT_PROJECT_ideabus");
                yield return WaitFrames(8);

                string projId = Prop<string>(projectsT, null, "CurrentId");
                _createdProjects.Add(projId);
                channel = UnityEngine.Object.FindAnyObjectByType(chanT);
                var root = Prop<UnityEngine.Object>(rootT, null, "Instance");
                var perf = UnityEngine.Object.FindAnyObjectByType(perfT);
                var dir = UnityEngine.Object.FindAnyObjectByType(dirT);
                var rig = UnityEngine.Object.FindAnyObjectByType(rigT);

                float leadDeadline = Time.realtimeSinceStartup + 5f;
                while (perfT.GetField("lead").GetValue(perf) == null && Time.realtimeSinceStartup < leadDeadline)
                    yield return null;

                // Verify BuildTake uses stable Sp01WorldItem.Id even after actor rename.
                var leadTf = (Transform)perfT.GetField("lead").GetValue(perf);
                Assert.IsNotNull(leadTf);
                var wi = leadTf.GetComponent(itemT);
                string stableId = Prop<string>(itemT, wi, "Id");
                leadTf.gameObject.name = "RenamedActor_M2Test";
                var builtTake = (ActorTake)Call(perfT, perf, "BuildTake");
                Assert.AreEqual(stableId, builtTake.actorId, "BuildTake must persist stable Sp01WorldItem.Id across renames");

                // Record a take so PlayBack has a saved shot.
                Call(chanT, channel, "HandleActionTap", "ACT_START");
                for (int i = 0; i < 4; i++)
                {
                    Call(rootT, root, "TickTakeAt", Time.time + i * 0.05f);
                    yield return null;
                }
                Call(chanT, channel, "HandleActionTap", "ACT_STOP");
                yield return WaitFrames(2);

                // Start replay and verify Open("home") is blocked cleanly without corrupting state.
                Call(chanT, channel, "HandleActionTap", "ACT_REPLAY");
                yield return WaitFrames(3);
                Assert.IsTrue(Prop<bool>(dirT, dir, "IsReplaying"));
                string blockedMsg = (string)Call(projectsT, null, "Open", "home");
                StringAssert.Contains("回放", blockedMsg);
                Assert.IsFalse(Prop<bool>(projectsT, null, "Home"), "Must not switch project mid-replay");

                // Exit replay, adjust camera FOV (marks dirty), then switch Home without explicit ACT_SAVE.
                Call(chanT, channel, "HandleActionTap", "ACT_EXITREVIEW");
                yield return WaitFrames(2);
                float fovBefore = ((UnityEngine.Camera)rigT.GetField("filmCamera").GetValue(rig)).fieldOfView;
                Call(dirT, dir, "Adjust", "wide", "A", 5f);
                float expectedFov = fovBefore + 4f;

                string openMsg = (string)Call(projectsT, null, "Open", "home");
                Assert.AreEqual("正在打开", openMsg);
                yield return WaitFrames(8);
                Assert.IsTrue(Prop<bool>(projectsT, null, "Home"));

                // Re-open the same project and verify camera FOV edit was flushed to disk!
                Call(projectsT, null, "Open", projId);
                yield return WaitFrames(8);
                rig = UnityEngine.Object.FindAnyObjectByType(rigT);
                var dto = (ShotPassportDto)Call(rigT, rig, "LoadShot", "A", 0);
                Assert.IsNotNull(dto);
                Assert.IsNotNull(dto.cameraTrajectory);
                Assert.AreEqual(expectedFov, dto.cameraTrajectory.samples[0].fov, 0.2f,
                    "Dirty camera edits must flush to ShotPassportStore on project switch/exit");
            }
            finally { LogAssert.ignoreFailingMessages = prev; }
        }

        [UnityTest]
        public IEnumerator P0_CameraStability_SyncParamsA_FixedDrift_AdjustNoJump_And_ReplaySpaceParity()
        {
            var prev = LogAssert.ignoreFailingMessages;
            LogAssert.ignoreFailingMessages = true;
            try
            {
                yield return SceneManager.LoadSceneAsync("Assets/Scenes/SP01_Studio.unity", LoadSceneMode.Single);
                yield return WaitFrames(6);

                var chanT = Sp01Type("Sp01SpatialChannel");
                var projectsT = Sp01Type("Sp01Projects");
                var rigT = Sp01Type("Sp01ShotRig");
                var dirT = Sp01Type("Sp01TakeDirector");
                var perfT = Sp01Type("Sp01Performance");
                var scaleT = Sp01Type("ScaleRig");
                var itemT = Sp01Type("Sp01WorldItem");

                var channel = UnityEngine.Object.FindAnyObjectByType(chanT);
                Call(chanT, channel, "HandleActionTap", "ACT_PROJECT_ideabus");
                yield return WaitFrames(8);

                string projId = Prop<string>(projectsT, null, "CurrentId");
                _createdProjects.Add(projId);

                var rig = UnityEngine.Object.FindAnyObjectByType(rigT);
                var dir = UnityEngine.Object.FindAnyObjectByType(dirT);
                var perf = UnityEngine.Object.FindAnyObjectByType(perfT);
                var scale = UnityEngine.Object.FindAnyObjectByType(scaleT);
                var cam = (UnityEngine.Camera)rigT.GetField("filmCamera").GetValue(rig);

                float leadDeadline = Time.realtimeSinceStartup + 5f;
                while (perfT.GetField("lead").GetValue(perf) == null && Time.realtimeSinceStartup < leadDeadline)
                    yield return null;

                // 1. SyncParamsA single-point/stationary must zero aTo-aEye delta so NudgeA never snaps into a dolly.
                var statTraj = new CameraTrajectory();
                Vector3 fixedEye = new Vector3(0.25f, 0.36f, -1.55f);
                Quaternion fixedRot = Quaternion.Euler(12f, 8f, 0f);
                statTraj.AddPoint(0f, fixedEye, fixedRot, 48f);
                Call(rigT, rig, "ApplyTrajectory", "A", statTraj, true);

                Vector3 aEye = (Vector3)rigT.GetField("aEye").GetValue(rig);
                Vector3 aTo = (Vector3)rigT.GetField("aTo").GetValue(rig);
                Assert.LessOrEqual(Vector3.Distance(aEye, aTo), 1e-4f, "SyncParamsA must set aTo = aEye for stationary trajectory");

                Call(rigT, rig, "SetFreeLook", "A", true);
                Call(rigT, rig, "Cut", "A", 0f);
                Vector3 posBeforeNudge = cam.transform.position;
                Quaternion rotBeforeNudge = cam.transform.rotation;

                Call(rigT, rig, "NudgeA", -2f);
                Assert.LessOrEqual(Vector3.Distance(posBeforeNudge, cam.transform.position), 1e-4f, "NudgeA must not snap position");
                Assert.LessOrEqual(Quaternion.Angle(rotBeforeNudge, cam.transform.rotation), 1e-3f, "NudgeA must not snap rotation");
                Assert.AreEqual(1, Prop<CameraTrajectory>(rigT, rig, "TrajectoryA").Count);

                // 2. Fixed-camera zero drift over 10 frames when actor moves and freeLookA == true.
                var leadTf = (Transform)perfT.GetField("lead").GetValue(perf);
                Vector3 p0 = cam.transform.position;
                Quaternion r0 = cam.transform.rotation;
                for (int i = 0; i < 10; i++)
                {
                    Call(perfT, perf, "ApplyAt", i / 9f);
                    Call(rigT, rig, "PlaceAt", "A", 0f);
                    yield return null;
                    Assert.LessOrEqual(Vector3.Distance(p0, cam.transform.position), 1e-4f, "Fixed cam A drifted in position");
                    Assert.LessOrEqual(Quaternion.Angle(r0, cam.transform.rotation), 1e-3f, "Fixed cam A drifted in rotation");
                }
                Call(perfT, perf, "Restore");

                // 3. Director Adjust yaw step must not jump beyond turnStep.
                Quaternion beforeYaw = cam.transform.rotation;
                Call(dirT, dir, "Adjust", "yawl", "A", 5f);
                float yawDelta = Quaternion.Angle(beforeYaw, cam.transform.rotation);
                Assert.LessOrEqual(yawDelta, 5.5f, $"Adjust yawl jumped {yawDelta:F2} deg");

                // 4. Replay space parity: save a non-local world-space take ("SP01_E3") and verify PlayBack uses world space at 1:20
                //    and does not teleport actor at 1:1.
                var wi = leadTf.GetComponent(itemT);
                string leadId = Prop<string>(itemT, wi, "Id");
                Vector3 targetWorldPos = leadTf.position + new Vector3(0.08f, 0f, -0.05f);
                var worldTake = new ActorTake { takeId = "SP01_E3", actorId = leadId, duration = 1f };
                worldTake.AddKeyframe(0f, targetWorldPos, Quaternion.identity, "e3_start");
                worldTake.AddKeyframe(1f, targetWorldPos + new Vector3(0.05f, 0f, 0f), Quaternion.identity, "e3_end");
                Call(rigT, rig, "RecordShot", "A", worldTake);

                Assert.IsTrue((bool)Call(dirT, dir, "PlayBack", "A", -1));
                yield return null;
                Assert.LessOrEqual(Vector3.Distance(leadTf.position, targetWorldPos), 0.02f,
                    "World-space take SP01_E3 must replay in world space at 1:20");

                // Switch to 1:1 and verify PlayBack does not apply 1:20 world coordinates to teleport actor.
                Call(dirT, dir, "StopPlayback");
                Call(scaleT, scale, "ApplyInstant", true);
                yield return null;
                Vector3 oneToOnePos = leadTf.position;
                Assert.IsTrue((bool)Call(dirT, dir, "PlayBack", "A", -1));
                yield return null;
                Assert.LessOrEqual(Vector3.Distance(leadTf.position, oneToOnePos), 0.35f,
                    "1:1 scale must guard non-local world-space actorTake against teleportation");
                Call(dirT, dir, "StopPlayback");
                Call(scaleT, scale, "ApplyInstant", false);
            }
            finally { LogAssert.ignoreFailingMessages = prev; }
        }

        [UnityTest]
        public IEnumerator P0_CameraAdjust_PitchUpDown_FromLockSubject_DoesNotSnap()
        {
            var prev = LogAssert.ignoreFailingMessages;
            LogAssert.ignoreFailingMessages = true;
            try
            {
                yield return SceneManager.LoadSceneAsync("Assets/Scenes/SP01_Studio.unity", LoadSceneMode.Single);
                yield return WaitFrames(6);

                var chanT = Sp01Type("Sp01SpatialChannel");
                var projectsT = Sp01Type("Sp01Projects");
                var rigT = Sp01Type("Sp01ShotRig");
                var dirT = Sp01Type("Sp01TakeDirector");
                var perfT = Sp01Type("Sp01Performance");

                var channel = UnityEngine.Object.FindAnyObjectByType(chanT);
                Call(chanT, channel, "HandleActionTap", "ACT_PROJECT_ideabus");
                yield return WaitFrames(8);
                _createdProjects.Add(Prop<string>(projectsT, null, "CurrentId"));

                var rig = UnityEngine.Object.FindAnyObjectByType(rigT);
                var dir = UnityEngine.Object.FindAnyObjectByType(dirT);
                var perf = UnityEngine.Object.FindAnyObjectByType(perfT);
                var cam = (UnityEngine.Camera)rigT.GetField("filmCamera").GetValue(rig);

                float leadDeadline = Time.realtimeSinceStartup + 5f;
                while (perfT.GetField("lead").GetValue(perf) == null && Time.realtimeSinceStartup < leadDeadline)
                    yield return null;

                // Ensure stored trajectory rotation differs markedly from locked look-at view on A.
                var trajA = new CameraTrajectory();
                trajA.AddPoint(0f, new Vector3(0.28f, 0.34f, -1.45f), Quaternion.Euler(2f, 38f, 0f), 46f);
                Call(rigT, rig, "ApplyTrajectory", "A", trajA, true);
                Call(rigT, rig, "SetFreeLook", "A", false);
                Call(rigT, rig, "Cut", "A", 0f);
                Quaternion rotBeforePitchU = cam.transform.rotation;

                Call(dirT, dir, "Adjust", "pitchu", "A", 5f);
                float pitchUDelta = Quaternion.Angle(rotBeforePitchU, cam.transform.rotation);
                Assert.That(pitchUDelta, Is.InRange(4.5f, 5.5f),
                    $"Adjust pitchu from lock-subject must turn ~5 deg without snap, got {pitchUDelta:F2}");

                // Also verify pitchd from lock-subject on B.
                var trajB = new CameraTrajectory();
                trajB.AddPoint(0f, new Vector3(-0.35f, 0.30f, -1.25f), Quaternion.Euler(-4f, -42f, 0f), 44f);
                trajB.AddPoint(2f, new Vector3(-0.18f, 0.28f, -1.05f), Quaternion.Euler(-4f, -42f, 0f), 44f);
                Call(rigT, rig, "ApplyTrajectory", "B", trajB, true);
                Call(rigT, rig, "SetFreeLook", "B", false);
                Call(rigT, rig, "Cut", "B", 0f);
                var camB = (UnityEngine.Camera)Call(rigT, rig, "CameraOf", "B");
                Assert.IsNotNull(camB);
                Quaternion rotBeforePitchD = camB.transform.rotation;

                Call(dirT, dir, "Adjust", "pitchd", "B", 5f);
                float pitchDDelta = Quaternion.Angle(rotBeforePitchD, camB.transform.rotation);
                Assert.That(pitchDDelta, Is.InRange(4.5f, 5.5f),
                    $"Adjust pitchd from lock-subject must turn ~5 deg without snap, got {pitchDDelta:F2}");
            }
            finally { LogAssert.ignoreFailingMessages = prev; }
        }

        [UnityTest]
        public IEnumerator P0_LocalTake_SP01_AB_Perf01_ReplaysInLocalSpace_AtSandboxAndOneToOne()
        {
            var prev = LogAssert.ignoreFailingMessages;
            LogAssert.ignoreFailingMessages = true;
            try
            {
                yield return SceneManager.LoadSceneAsync("Assets/Scenes/SP01_Studio.unity", LoadSceneMode.Single);
                yield return WaitFrames(6);

                var chanT = Sp01Type("Sp01SpatialChannel");
                var projectsT = Sp01Type("Sp01Projects");
                var rigT = Sp01Type("Sp01ShotRig");
                var dirT = Sp01Type("Sp01TakeDirector");
                var perfT = Sp01Type("Sp01Performance");
                var scaleT = Sp01Type("ScaleRig");
                var itemT = Sp01Type("Sp01WorldItem");

                var channel = UnityEngine.Object.FindAnyObjectByType(chanT);
                Call(chanT, channel, "HandleActionTap", "ACT_PROJECT_ideabus");
                yield return WaitFrames(8);
                _createdProjects.Add(Prop<string>(projectsT, null, "CurrentId"));

                var rig = UnityEngine.Object.FindAnyObjectByType(rigT);
                var dir = UnityEngine.Object.FindAnyObjectByType(dirT);
                var perf = UnityEngine.Object.FindAnyObjectByType(perfT);
                var scale = UnityEngine.Object.FindAnyObjectByType(scaleT);

                float leadDeadline = Time.realtimeSinceStartup + 5f;
                while (perfT.GetField("lead").GetValue(perf) == null && Time.realtimeSinceStartup < leadDeadline)
                    yield return null;

                var leadTf = (Transform)perfT.GetField("lead").GetValue(perf);
                var wi = leadTf.GetComponent(itemT);
                string leadId = Prop<string>(itemT, wi, "Id");

                Vector3 expectedLocal = new Vector3(-0.14f, 0.018f, 0.09f);
                var abTake = new ActorTake { takeId = "SP01_AB_Perf01", actorId = leadId, duration = 1f };
                abTake.AddKeyframe(0f, expectedLocal, Quaternion.Euler(0f, 35f, 0f), "perf_start");
                abTake.AddKeyframe(1f, expectedLocal + new Vector3(0.08f, 0f, -0.04f), Quaternion.Euler(0f, 180f, 0f), "perf_end");
                Call(rigT, rig, "RecordShot", "A", abTake);

                // Sandbox 1:20 must replay SP01_AB_Perf01 in lead.parent-local space.
                Assert.IsTrue((bool)Call(dirT, dir, "PlayBack", "A", -1));
                yield return null;
                Assert.LessOrEqual(Vector3.Distance(leadTf.localPosition, expectedLocal), 0.02f,
                    "SP01_AB_Perf01 must apply localPosition at 1:20");
                Call(dirT, dir, "StopPlayback");

                // 1:1 must STILL replay SP01_AB_Perf01 in local space (not dropped as non-local!).
                Call(scaleT, scale, "ApplyInstant", true);
                yield return null;
                Assert.IsTrue((bool)Call(dirT, dir, "PlayBack", "A", -1));
                yield return null;
                Assert.LessOrEqual(Vector3.Distance(leadTf.localPosition, expectedLocal), 0.02f,
                    "SP01_AB_Perf01 must replay in localPosition at 1:1 instead of dropping or teleporting");
                Call(dirT, dir, "StopPlayback");
                Call(scaleT, scale, "ApplyInstant", false);
            }
            finally { LogAssert.ignoreFailingMessages = prev; }
        }

        [UnityTest]
        public IEnumerator P0_NetworkSession_SnapshotBurst85Entries_JoinStaysConnected()
        {
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            int port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();

            var host = new NetworkSession { SceneId = "SP01" };
            var client = new NetworkSession { SceneId = "SP01" };
            try
            {
                host.StartHost(port, ParticipantRole.Director);
                for (int i = 0; i < 85; i++)
                {
                    host.BroadcastSceneEdit(new SceneEditData
                    {
                        actorId = $"actor.burst.{i:D2}",
                        px = i * 0.01f,
                        py = 0f,
                        pz = 0.05f,
                        rx = 0f, ry = 0f, rz = 0f, rw = 1f,
                        fullRotation = true,
                        revision = 1,
                        actionTag = "burst_seed"
                    });
                }

                int receivedEdits = 0;
                client.OnSceneEditReceived += _ => receivedEdits++;
                client.Connect("127.0.0.1", port, ParticipantRole.Observer, "BurstJoiner");

                float deadline = Time.realtimeSinceStartup + 4f;
                while (Time.realtimeSinceStartup < deadline &&
                       (client.State != NetworkSession.SessionState.Connected || receivedEdits < 85))
                {
                    host.Tick();
                    client.Tick();
                    yield return null;
                }

                Assert.AreEqual(NetworkSession.SessionState.Connected, client.State,
                    "Client join must survive >= 85 snapshot writes without MaxPendingWrites disconnect");
                Assert.AreEqual(85, receivedEdits, "Client must receive full 85-entry SceneEdit snapshot burst");
            }
            finally
            {
                client.Disconnect();
                host.Disconnect();
            }
        }
    }
}
