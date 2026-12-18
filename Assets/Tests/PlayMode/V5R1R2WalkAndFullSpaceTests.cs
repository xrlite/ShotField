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
    /// <summary>
    /// M3 PlayMode 验收：R1 Full Space 1:1 切窗与 HUD/输入完整性；
    /// R2 沙盘点演员 → 点地面避障寻路、贴地、朝向、步态与 Sp01Performance/Sp01CastPath 同步。
    /// </summary>
    [TestFixture]
    public sealed class V5R1R2WalkAndFullSpaceTests
    {
        const string ScenePath = "Assets/Scenes/SP01_Studio.unity";
        readonly List<UnityEngine.Object> _spawned = new List<UnityEngine.Object>();
        string _createdProject;
        object _priorOfflineChoice;
        bool _restoredChoice;
        bool _priorOfflineDemo;
        bool _priorIgnoreLogs;

        static string OutMode(Type volT, object vol)
        {
            var cfg = Get(volT, vol, "OutputConfiguration");
            Assert.IsNotNull(cfg, "OutputConfiguration missing");
            return Get(cfg.GetType(), cfg, "mode").ToString();
        }
        GameObject SpawnCube(Transform space, string name, Vector3 pos, Vector3 scale)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name; go.transform.SetParent(space, false);
            go.transform.localPosition = pos; go.transform.localScale = scale;
            _spawned.Add(go); return go;
        }
        static Type T(string name) { var t = PlayModeTestHelpers.FindTypeByName(name); Assert.IsNotNull(t, "Missing type " + name); return t; }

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
                if (m.Name == name && m.GetParameters().Length == (args != null ? args.Length : 0)) return m.Invoke(target, args);
            Assert.Fail("Missing method " + t.Name + "." + name + "/" + (args != null ? args.Length : 0));
            return null;
        }

        static IEnumerator WaitFrames(int n) { for (int i = 0; i < n; i++) yield return null; }

        static IEnumerator WaitUntil(Func<bool> cond, float timeout, string what)
        {
            float deadline = Time.realtimeSinceStartup + timeout;
            while (!cond() && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.IsTrue(cond(), "Timeout " + timeout + "s: " + what);
        }

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _priorIgnoreLogs = LogAssert.ignoreFailingMessages; _priorOfflineDemo = LabFeatureFlags.OfflineDemo;
            var choice = PlayModeTestHelpers.FindTypeByName("Sp01GuideCard")?.GetField("offlineChoice", BindingFlags.NonPublic | BindingFlags.Static);
            if (choice != null) { _priorOfflineChoice = choice.GetValue(null); choice.SetValue(null, true); _restoredChoice = true; }
            LabFeatureFlags.SetOfflineDemo(true); yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            var prev = LogAssert.ignoreFailingMessages;
            LogAssert.ignoreFailingMessages = true;
            try
            {
                for (int i = _spawned.Count - 1; i >= 0; i--) if (_spawned[i] != null) UnityEngine.Object.DestroyImmediate(_spawned[i]);
                _spawned.Clear();
                var rigT = PlayModeTestHelpers.FindTypeByName("ScaleRig");
                var rig = rigT != null ? UnityEngine.Object.FindAnyObjectByType(rigT) : null;
                if (rig != null && (bool)Get(rigT, rig, "IsOneToOne")) Call(rigT, rig, "ApplyInstant", false);
                LabFeatureFlags.SetOfflineDemo(_priorOfflineDemo); LabFeatureFlags.Load();
                if (_restoredChoice) { PlayModeTestHelpers.FindTypeByName("Sp01GuideCard")?.GetField("offlineChoice", BindingFlags.NonPublic | BindingFlags.Static)?.SetValue(null, _priorOfflineChoice); _restoredChoice = false; }
                var projectsT = PlayModeTestHelpers.FindTypeByName("Sp01Projects");
                if (projectsT != null)
                {
                    if (!(bool)Get(projectsT, null, "Home")) Call(projectsT, null, "Open", "home");
                    if (!string.IsNullOrEmpty(_createdProject))
                    {
                        string dir = Path.Combine(SceneEditStateStore.DefaultFolder(), "Projects", _createdProject);
                        if (Directory.Exists(dir)) Call(projectsT, null, "Archive", _createdProject);
                        _createdProject = null;
                    }
                }
                else SceneManager.LoadSceneAsync(ScenePath, LoadSceneMode.Single);
                yield return WaitFrames(4);
            }
            finally { LogAssert.ignoreFailingMessages = prev; LogAssert.ignoreFailingMessages = _priorIgnoreLogs; }
        }

        IEnumerator EnterProject(string actionTap, bool waitForActor)
        {
            yield return SceneManager.LoadSceneAsync(ScenePath, LoadSceneMode.Single);
            yield return WaitFrames(8);
            var projectsT = T("Sp01Projects"); var chanT = T("Sp01SpatialChannel");
            var channel = UnityEngine.Object.FindAnyObjectByType(chanT); Assert.IsNotNull(channel, "Sp01SpatialChannel missing");
            Call(chanT, channel, "HandleActionTap", actionTap); yield return WaitFrames(4);
            yield return WaitUntil(() => !(bool)Get(projectsT, null, "Home"), 20f, "leave home");
            _createdProject = Get(projectsT, null, "CurrentId") as string; yield return WaitFrames(4);
            var stageCompT = T("Sp01ProjectStage"); var stageComp = UnityEngine.Object.FindAnyObjectByType(stageCompT, FindObjectsInactive.Include);
            if (stageComp != null) yield return WaitUntil(() => !(bool)Get(stageCompT, stageComp, "IsSeedingIdea"), 20f, "idea seeded");
            if (waitForActor) yield return WaitUntil(() => FindItemPiece(true, "actor") != null, 12f, "actor spawned");
            yield return WaitFrames(4);
        }

        static Component FindItemPiece(bool actor, string requiredSource = null)
        {
            var itemT = T("Sp01WorldItem");
            var pieceT = T("Sp01Piece");
            Component fallback = null;
            foreach (var o in UnityEngine.Object.FindObjectsByType(itemT, FindObjectsInactive.Exclude))
            {
                if (!(o is Component c)) continue;
                if (actor && !(bool)Get(itemT, c, "Actor")) continue;
                string src = Get(itemT, c, "Source") as string;
                if (!actor && src != "ground") continue;
                var piece = c.GetComponent(pieceT);
                if (requiredSource == null || src == requiredSource) return piece;
                if (fallback == null) fallback = piece;
            }
            return fallback;
        }

        static void AssertHudRayHit(Transform hudRoot, Camera cam, string label, bool checkWorldOcclusion = false)
        {
            Assert.IsNotNull(hudRoot, label + " root missing");
            Assert.IsTrue(hudRoot.gameObject.activeInHierarchy, label + " must be active");
            Assert.IsNotNull(cam, "Camera.main missing");
            Physics.SyncTransforms();
            Collider hitTarget = null;
            foreach (var bc in hudRoot.GetComponentsInChildren<BoxCollider>(false))
                if (bc.enabled && bc.gameObject.activeInHierarchy && !bc.isTrigger && bc.bounds.size.sqrMagnitude > 1e-6f) { hitTarget = bc; break; }
            Assert.IsNotNull(hitTarget, label + " has no active raycastable BoxCollider");
            Vector3 toCol = hitTarget.bounds.center - cam.transform.position;
            Assert.Greater(Vector3.Dot(toCol.normalized, cam.transform.forward), 0.1f, label + " must be in front of camera");
            Assert.IsTrue(Physics.Raycast(cam.transform.position, toCol.normalized, out var hit, 6f, checkWorldOcclusion ? ~0 : (1 << 5), QueryTriggerInteraction.Ignore), label + " raycast missed");
            Assert.AreEqual(hitTarget, hit.collider, label + " raycast hit unexpected collider: " + hit.collider.name);
        }

        [UnityTest]
        public IEnumerator R1_FullSpace_WindowSwitch_HudAnchors_And_InputIntegrity()
        {
            var prevIgnore = LogAssert.ignoreFailingMessages;
            LogAssert.ignoreFailingMessages = true;
            try
            {
                yield return EnterProject("ACT_PROJECT_blank", false);
                var rigT = T("ScaleRig"); var rig = UnityEngine.Object.FindAnyObjectByType(rigT);
                Assert.IsNotNull(rig, "ScaleRig missing");
                Assert.IsTrue((bool)Get(rigT, rig, "switchWindowOnDevice"), "switchWindowOnDevice must be true");
                var volT = T("SpatialCamera"); var vol = UnityEngine.Object.FindAnyObjectByType(volT); Assert.IsNotNull(vol, "SpatialCamera missing");
                var anchorT = T("Sp01UiAnchor"); var shell = UnityEngine.Object.FindAnyObjectByType(T("V5StudioShellBridge"));
                var expT = T("V5ProductExperience"); var exp = Get(T("V5StudioShellBridge"), shell, "Experience"); Assert.IsNotNull(exp, "V5ProductExperience missing");

                // Sandbox (Constrained) baseline
                Assert.AreEqual("Constrained", OutMode(volT, vol), "Sandbox must be Constrained");
                Assert.IsFalse((bool)Get(anchorT, null, "IsFullSpace"), "IsFullSpace must be false in Sandbox");
                Vector3 farPoint = new Vector3(10f, 10f, 10f);
                Assert.Greater(Vector3.Distance((Vector3)Call(anchorT, null, "Clamp", farPoint, 0.05f), farPoint), 1f, "Clamp must bound world points in Constrained");
                AssertHudRayHit(Get(expT, exp, "HighFreqRoot") as Transform, Camera.main, "Sandbox HighFreqRoot");

                // Mid-blend SwitchMode reversal -> settle at 1:1 Unconstrained Full Space + anchor refresh
                Call(rigT, rig, "SwitchMode", true);
                yield return new WaitForSecondsRealtime(0.28f);
                float b1 = (float)Get(rigT, rig, "Blend"), k1 = (float)Get(rigT, rig, "m_CurrentK");
                Assert.IsTrue((bool)Get(rigT, rig, "IsOneToOne") && b1 > 0f && b1 < 1f && k1 > 0f && k1 < 1f, "Mid-blend SwitchMode(true) state");
                Call(rigT, rig, "SwitchMode", false);
                yield return new WaitForSecondsRealtime(0.05f);
                float b2 = (float)Get(rigT, rig, "Blend"), k2 = (float)Get(rigT, rig, "m_CurrentK");
                Assert.IsTrue(!(bool)Get(rigT, rig, "IsOneToOne") && b2 > 0f && b2 < 1f && k2 > 0f && k2 < 1f, "Mid-blend SwitchMode(false) reversal");
                Assert.AreEqual("Constrained", OutMode(volT, vol), "Reversal to Constrained");
                Call(rigT, rig, "SwitchMode", true);
                yield return WaitUntil(() => (bool)Get(rigT, rig, "IsOneToOne") && (float)Get(rigT, rig, "Blend") >= 1f, 2.0f, "SwitchMode(true) blend");
                yield return WaitFrames(3);

                Assert.AreEqual("Unconstrained", OutMode(volT, vol), "1:1 must switch to Unconstrained");
                Assert.IsTrue((bool)Get(anchorT, null, "IsFullSpace"), "IsFullSpace must be true in 1:1");
                Assert.Less(Vector3.Distance((Vector3)Call(anchorT, null, "Clamp", farPoint, 0.05f), farPoint), 1e-4f, "Clamp must return world unmodified in Unconstrained");
                AssertHudRayHit(Get(expT, exp, "HighFreqRoot") as Transform, Camera.main, "1:1 HighFreqRoot", true);

                var chT = T("Sp01SpatialChannel"); var ch = UnityEngine.Object.FindAnyObjectByType(chT);
                Call(chT, ch, "RearmInputAfterWindowSwitch");
                Assert.IsFalse((bool)Get(chT, ch, "IsPointerActive"), "RearmInputAfterWindowSwitch must leave pointer clean");

                // Exit back to Sandbox via ApplyInstant(false)
                Call(rigT, rig, "ApplyInstant", false);
                yield return WaitFrames(4);
                Assert.AreEqual("Constrained", OutMode(volT, vol), "Exit must return to Constrained");
                Assert.IsFalse((bool)Get(anchorT, null, "IsFullSpace"), "IsFullSpace must be false after exit");
                AssertHudRayHit(Get(expT, exp, "TopRoot") as Transform, Camera.main, "Sandbox TopRoot after exit", true);
            }
            finally { LogAssert.ignoreFailingMessages = prevIgnore; }
        }

        [UnityTest]
        public IEnumerator R2_Sandbox_ClickActor_ClickGround_ObstacleWalk_Gait_And_RouteSync()
        {
            var prevIgnore = LogAssert.ignoreFailingMessages;
            LogAssert.ignoreFailingMessages = true;
            try
            {
                yield return EnterProject("ACT_PROJECT_ideabus", true);
                var actorPiece = FindItemPiece(true, "actor"); var groundPiece = FindItemPiece(false);
                Assert.IsNotNull(actorPiece, "user.actor.* missing"); Assert.IsNotNull(groundPiece, "ground Sp01Piece missing");
                var actor = actorPiece.transform; var space = actor.parent;
                var deckGo = GameObject.Find("Stage/ProjectPreview/Deck"); Assert.IsNotNull(deckGo, "Deck missing");
                var deckCol = deckGo.GetComponent<Collider>(); var groundCol = groundPiece.GetComponentInChildren<Collider>();
                Assert.IsNotNull(deckCol, "Deck collider missing"); Assert.IsNotNull(groundCol, "Ground piece collider missing");

                // Select actor via Sp01PointerInput.BeginAt + low-drag EndDrag
                var pointerT = T("Sp01PointerInput"); var pointer = UnityEngine.Object.FindAnyObjectByType(pointerT); var walkT = T("Sp01ActorWalk");
                Assert.IsTrue((bool)Call(pointerT, pointer, "BeginAt", actorPiece.gameObject), "BeginAt actor failed");
                yield return WaitFrames(2); Call(pointerT, pointer, "EndDrag"); yield return WaitFrames(2);
                Assert.AreSame(actorPiece, Call(walkT, null, "SelectedActorPiece") as Component, "Actor must stay selected");

                // Ground Sp01Piece must NOT steal selection and must route to walk
                int blankBefore = (int)Get(pointerT, pointer, "BlankTapSerial");
                Assert.IsFalse((bool)Call(pointerT, pointer, "BeginAt", groundPiece.gameObject), "Ground piece must not steal BeginAt");
                Vector3 groundTapPt = groundCol.bounds.center;
                if (Vector2.Distance(new Vector2(groundTapPt.x, groundTapPt.z), new Vector2(actor.position.x, actor.position.z)) < 0.08f)
                    groundTapPt += new Vector3(groundCol.bounds.extents.x * 0.45f, 0f, 0f);
                Assert.IsTrue((bool)Call(pointerT, pointer, "HandleWorldHit", groundCol.gameObject, groundTapPt), "HandleWorldHit on ground piece failed");
                Assert.AreSame(actorPiece, Call(walkT, null, "SelectedActorPiece") as Component, "Ground click must preserve actor selection");
                Assert.AreEqual(blankBefore, (int)Get(pointerT, pointer, "BlankTapSerial"), "Ground click must not increment BlankTapSerial");
                Call(walkT, null, "Stop", actor);

                // Place actor at (-0.22, y, -0.15) & solid obstacle at (0, y, -0.15), target at (+0.22, y, -0.15)
                float deckTopLocalY = space.InverseTransformPoint(new Vector3(0f, deckCol.bounds.max.y, 0f)).y;
                actor.localPosition = new Vector3(-0.22f, deckTopLocalY, -0.15f);
                actor.localRotation = Quaternion.identity;
                var obsCol = SpawnCube(space, "TestWalkObstacle", new Vector3(0f, deckTopLocalY + 0.06f, -0.15f), new Vector3(0.10f, 0.12f, 0.12f)).GetComponent<BoxCollider>();
                Physics.SyncTransforms();

                Vector3 targetWorld = space.TransformPoint(new Vector3(0.22f, deckTopLocalY, -0.15f));
                Quaternion startRot = actor.rotation;
                Assert.IsTrue((bool)Call(pointerT, pointer, "HandleWorldHit", deckCol.gameObject, targetWorld), "Detour walk trigger failed");
                yield return WaitFrames(2);

                var perfT = T("Sp01Performance");
                var perf = UnityEngine.Object.FindAnyObjectByType(perfT);
                Assert.IsNotNull(perf, "Sp01Performance missing");
                float routeLen = (float)Call(perfT, perf, "RouteLength", actor);
                Assert.Greater(routeLen, 0.45f, "Detour route length must exceed straight 0.44m");
                if (Get(perfT, perf, "lead") as Transform == actor)
                {
                    var leadWps = Get(perfT, perf, "leadWaypoints") as IList<Vector3>;
                    Assert.IsNotNull(leadWps, "leadWaypoints missing");
                    Assert.GreaterOrEqual(leadWps.Count, 3, "Detour must produce >= 3 waypoints");
                    object[] sampleArgs = { 0.5f, Vector3.zero, Quaternion.identity };
                    perfT.GetMethod("SampleLead").Invoke(perf, sampleArgs);
                    Assert.Greater(Mathf.Abs(((Vector3)sampleArgs[1]).z - (-0.15f)), 0.02f, "SampleLead must follow obstacle detour");
                }
                var castPath = UnityEngine.Object.FindAnyObjectByType(T("Sp01CastPath")) as Component;
                Assert.IsNotNull(castPath, "Sp01CastPath missing");
                Assert.AreEqual(0, castPath.GetComponentsInChildren<LineRenderer>(true).Length, "LineRenderer forbidden under Sp01CastPath");
                var lineT = T("V5SpatialLine");
                var lines = castPath.GetComponentsInChildren(lineT, false);
                Assert.GreaterOrEqual(lines.Length, 1, "Sp01CastPath must render active V5SpatialLine");
                Assert.GreaterOrEqual((int)Get(lineT, lines[0], "SegmentCount"), 2, "Detour polyline must have >= 2 segments");

                var anim = actor.GetComponentInChildren<Animator>();
                var gaitClip = Get(perfT, perf, "gaitClip") as AnimationClip;
                Transform legBone = anim != null && anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.LeftUpperLeg) : null;
                Quaternion legStand = legBone != null ? legBone.localRotation : Quaternion.identity;
                bool sawTurn = false, sawGait = false;
                float deadline = Time.realtimeSinceStartup + 6f;
                while ((bool)Call(walkT, null, "IsMoving", actor) && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                    Vector3 ap = actor.position;
                    Bounds ob = obsCol.bounds;
                    Assert.IsFalse(ap.x > ob.min.x && ap.x < ob.max.x && ap.z > ob.min.z && ap.z < ob.max.z, "Actor penetrated obstacle");
                    Assert.Less(Mathf.Abs(actor.localPosition.y - deckTopLocalY), 0.04f, "Actor must stay grounded");
                    if (Quaternion.Angle(startRot, actor.rotation) > 5f) sawTurn = true;
                    if (legBone != null && gaitClip != null && Quaternion.Angle(legStand, legBone.localRotation) > 0.5f) sawGait = true;
                }
                Assert.IsFalse((bool)Call(walkT, null, "IsMoving", actor), "Actor walk must finish");
                Assert.IsTrue(sawTurn, "Actor must turn toward walk direction");
                if (legBone != null && gaitClip != null) Assert.IsTrue(sawGait, "Actor gait must animate during walk");
                Assert.Less(Vector2.Distance(new Vector2(actor.localPosition.x, actor.localPosition.z), new Vector2(0.22f, -0.15f)), 0.07f, "Actor must reach goal");
                if (Get(perfT, perf, "lead") as Transform == actor)
                {
                    Assert.IsTrue((bool)Call(perfT, perf, "ApplyAt", 0.5f), "ApplyAt(0.5) failed");
                    Assert.Greater(Mathf.Abs(actor.localPosition.z - (-0.15f)), 0.02f, "ApplyAt(0.5) must follow detour");
                    Call(perfT, perf, "Restore");
                }

                // Sub-floor collider exclusion + SetLead route preservation on non-lead actor
                SpawnCube(space, "TestSubFloorCollider", new Vector3(0f, deckTopLocalY - 0.14f, -0.28f), new Vector3(0.12f, 0.10f, 0.16f));
                var extraPiece = FindItemPiece(true, "extra"); Assert.IsNotNull(extraPiece, "Non-lead actor (extra) missing");
                var extra = extraPiece.transform; extra.localPosition = new Vector3(-0.20f, deckTopLocalY, -0.28f);
                Physics.SyncTransforms();
                object[] mvArgs = { extraPiece, space.TransformPoint(new Vector3(0.20f, deckTopLocalY, -0.28f)), null };
                Assert.IsTrue((bool)walkT.GetMethod("MoveActorTo").Invoke(null, mvArgs), "Sub-floor collider must not block walk");
                Assert.Less((float)Call(perfT, perf, "RouteLength", extra), 0.42f, "Sub-floor collider must not force detour");
                Call(walkT, null, "Stop", extra);
                Call(perfT, perf, "SetLead", extra);
                yield return WaitFrames(2);
                Assert.IsTrue((bool)Get(perfT, perf, "leadRouteSet"), "SetLead must preserve leadRouteSet");
                Assert.Greater((float)Call(perfT, perf, "RouteLength", extra), 0.02f, "SetLead must preserve RouteLength");
                Assert.GreaterOrEqual((Get(perfT, perf, "leadWaypoints") as IList<Vector3>)?.Count ?? 0, 2, "SetLead must keep leadWaypoints");
                Assert.GreaterOrEqual(castPath.GetComponentsInChildren(lineT, false).Length, 1, "Sp01CastPath must render active V5SpatialLine after SetLead");

                // Click directly inside obstacle: must stop cleanly before obstacle without penetrating
                Vector3 insideObsWorld = space.TransformPoint(new Vector3(0f, deckTopLocalY, -0.15f));
                if ((bool)Call(pointerT, pointer, "HandleWorldHit", deckCol.gameObject, insideObsWorld))
                    yield return WaitUntil(() => !(bool)Call(walkT, null, "IsMoving", actor), 5f, "stop before obstacle");
                Bounds obFinal = obsCol.bounds; Vector3 pFinal = actor.position;
                Assert.IsFalse(pFinal.x > obFinal.min.x && pFinal.x < obFinal.max.x && pFinal.z > obFinal.min.z && pFinal.z < obFinal.max.z, "Actor penetrated obstacle");

                // Guard: ground click in 1:1 mode must NOT trigger sandbox walk
                var rigT = T("ScaleRig");
                Call(rigT, UnityEngine.Object.FindAnyObjectByType(rigT), "ApplyInstant", true);
                yield return WaitFrames(2);
                Assert.IsFalse((bool)Call(pointerT, pointer, "HandleWorldHit", deckCol.gameObject, targetWorld), "1:1 must block sandbox click-to-walk");
                Assert.IsFalse((bool)Call(walkT, null, "IsMoving", actor), "Actor must not start walking in 1:1");
            }
            finally { LogAssert.ignoreFailingMessages = prevIgnore; }
        }
    }
}
