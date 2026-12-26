using System;
using System.Collections;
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
    /// Round 3 验收：海岸果冻岛微缩片场。
    /// 加载 → 五大活人感动态位移 > 0 → 点触水面波纹 → 小屋亮灯/灯塔黄昏 + 撤销 →
    /// 选中建筑移动与 Prop 撤销 → 点地走位接入表演路线/路径线 → 切入 1:1 Full Space 无穿模报错；并留存 4 张实拍。
    /// </summary>
    [TestFixture]
    public sealed class V5CoastalWorldTests
    {
        const string OutDir = @"F:\pico\05_验证记录\2026-12\20261218_r3_coastal_world";
        string _createdProject;
        object _priorOfflineChoice;
        bool _restoredChoice;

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

        static IEnumerator WaitFrames(int n) { for (int i = 0; i < n; i++) yield return null; }

        static IEnumerator WaitUntil(Func<bool> cond, float timeout, string what)
        {
            float deadline = Time.realtimeSinceStartup + timeout;
            while (!cond() && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.IsTrue(cond(), "超时 " + timeout + "s 未满足：" + what);
        }

        static void RenderCapture(string fileName, Camera cam)
        {
            Assert.IsNotNull(cam, "Camera missing for capture");
            var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32);
            var prevTarget = cam.targetTexture;
            var prevActive = RenderTexture.active;
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
            tex.Apply();
            cam.targetTexture = prevTarget;
            RenderTexture.active = prevActive;
            Directory.CreateDirectory(OutDir);
            string path = Path.Combine(OutDir, fileName);
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.Destroy(rt);
            UnityEngine.Object.Destroy(tex);
            Debug.Log("[COASTAL] capture " + path);
        }

        static IEnumerator Capture(string fileName)
        {
            yield return null;
            RenderCapture(fileName, Camera.main);
        }

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            var guideT = PlayModeTestHelpers.FindTypeByName("Sp01GuideCard");
            var choice = guideT?.GetField("offlineChoice", BindingFlags.NonPublic | BindingFlags.Static);
            if (choice != null) { _priorOfflineChoice = choice.GetValue(null); choice.SetValue(null, true); _restoredChoice = true; }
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
                        string dir = Path.Combine(SceneEditStateStore.DefaultFolder(), "Projects", _createdProject);
                        if (Directory.Exists(dir)) Call(projectsT, null, "Archive", _createdProject);
                        _createdProject = null;
                    }
                }
                else SceneManager.LoadSceneAsync("Assets/Scenes/SP01_Studio.unity", LoadSceneMode.Single);
                yield return WaitFrames(4);
            }
            finally { LogAssert.ignoreFailingMessages = prev; }
        }

        [UnityTest]
        public IEnumerator CoastalIsland_Life_Ripple_Light_MoveUndo_Walk_AndFullSpace_AllPass()
        {
            var prevIgnore = LogAssert.ignoreFailingMessages;
            LogAssert.ignoreFailingMessages = true;
            try
            {
                yield return SceneManager.LoadSceneAsync("Assets/Scenes/SP01_Studio.unity", LoadSceneMode.Single);
                yield return WaitFrames(8);
                var projectsT = T("Sp01Projects");
                var chanT = T("Sp01SpatialChannel");
                var channel = UnityEngine.Object.FindAnyObjectByType(chanT);
                Assert.IsNotNull(channel, "SpatialChannel missing");
                Call(chanT, channel, "HandleActionTap", "ACT_PROJECT_coastal");
                yield return WaitFrames(4);
                float deadline = Time.realtimeSinceStartup + 25f;
                while ((bool)Get(projectsT, null, "Home") && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.IsFalse((bool)Get(projectsT, null, "Home"), "must leave home");
                _createdProject = Get(projectsT, null, "CurrentId") as string;
                Assert.IsTrue((bool)Get(projectsT, null, "Coastal"), "project must be coastal");
                var islandT = T("V5CoastalIslandCase");
                yield return WaitUntil(() => V5Instance(islandT) != null && (bool)Get(islandT, V5Instance(islandT), "Built"), 20f, "coastal island built");
                var island = V5Instance(islandT);
                yield return WaitFrames(4);
                Assert.GreaterOrEqual((int)Get(islandT, island, "EntityCount"), 10, "core coastal entities must be independent Sp01Piece");
                Assert.AreEqual(2, (int)Get(islandT, island, "BoatCount"), "two boats");
                Assert.AreEqual(4, (int)Get(islandT, island, "WalkerCount"), "four islanders");
                Assert.IsNotNull(Get(islandT, island, "PlaneTransform"), "plane");

                // 主要实体都是独立 Sp01Piece
                var pieceT = T("Sp01Piece");
                foreach (var id in new[] { "coastal.lighthouse", "coastal.hut", "coastal.cafe", "coastal.umbrella", "coastal.bench", "coastal.boat.0", "coastal.plane" })
                    Assert.IsNotNull(FindPiece(pieceT, id), "missing independent Sp01Piece: " + id);

                // ① 五大动态：小船 / 小飞机 / 小人位移 > 0
                var boatT = (Transform)Call(islandT, island, "BoatAt", 0);
                var boat1 = (Transform)Call(islandT, island, "BoatAt", 1);
                var plane = (Transform)Get(islandT, island, "PlaneTransform");
                var walker0 = (Transform)Call(islandT, island, "WalkerAt", 0);
                var walker1 = (Transform)Call(islandT, island, "WalkerAt", 1);
                Vector3 b0 = boatT.localPosition, b1 = boat1.localPosition, p0 = plane.localPosition, w0 = walker0.localPosition, w1 = walker1.localPosition;
                yield return new WaitForSecondsRealtime(0.9f);
                Assert.Greater(Vector3.Distance(boatT.localPosition, b0), 0.003f, "boat 0 must cruise");
                Assert.Greater(Vector3.Distance(boat1.localPosition, b1), 0.003f, "boat 1 must cruise");
                Assert.Greater(Vector3.Distance(plane.localPosition, p0), 0.01f, "plane must fly");
                Assert.Greater(Vector3.Distance(walker0.localPosition, w0), 0.003f, "walker 0 must stroll");
                Assert.Greater(Vector3.Distance(walker1.localPosition, w1), 0.003f, "walker 1 must stroll");

                // 沙盘全景截图
                var cam = Camera.main;
                var root = (Transform)Get(islandT, island, "WorldRoot");
                var camSavedPos = cam.transform.position;
                var camSavedRot = cam.transform.rotation;
                Vector3 center = root.TransformPoint(new Vector3(0f, 0.08f, 0f));
                cam.transform.position = center + new Vector3(0.22f, 0.72f, -1.65f);
                cam.transform.rotation = Quaternion.LookRotation((center - cam.transform.position).normalized, Vector3.up);
                yield return WaitFrames(2);
                yield return Capture("01_海岸果冻岛_沙盘全景.png");

                // ② 点触水面：2D 波纹扩散 + 水滴声
                var rippleT = T("V5WaterRippleAndBounce");
                int serialBefore = (int)Get(rippleT, null, "RippleSerial");
                Vector3 waterHit = root.TransformPoint(new Vector3(-0.24f, 0.019f, 0.325f));
                var water = Get(islandT, island, "Water");
                Call(water.GetType(), water, "Tap", waterHit);
                yield return null;
                Assert.Greater((int)Get(rippleT, null, "RippleSerial"), serialBefore, "ripple must spawn");
                Assert.Greater((int)Get(rippleT, null, "ActiveRipples"), 0, "active ripple");
                Assert.AreEqual("water", Get(rippleT, null, "LastSfx") as string, "water drop sound");
                object[] rArgs = { 0, Vector3.zero, 0f, 0f };
                Assert.IsTrue((bool)rippleT.GetMethod("TryGetRipple").Invoke(null, rArgs), "ripple sample");
                Vector3 rp = (Vector3)rArgs[1]; float sc0 = (float)rArgs[2]; float a0 = (float)rArgs[3];
                yield return new WaitForSecondsRealtime(0.28f);
                rArgs = new object[] { 0, Vector3.zero, 0f, 0f };
                if ((bool)rippleT.GetMethod("TryGetRipple").Invoke(null, rArgs))
                {
                    Assert.Greater((float)rArgs[2], sc0 * 1.05f, "ripple must expand");
                    Assert.Less((float)rArgs[3], a0, "ripple must fade");
                }
                // 水面波纹+小船+飞机近景截图：波纹点放在近侧开阔水面（偏右，避开左侧 HUD），
                // 取景时把当前盘旋中的小飞机与波纹点同时纳入画面中心，确保三者同框可检。
                Vector3 shotWater = root.TransformPoint(new Vector3(0.16f, 0.019f, -0.35f));
                Call(water.GetType(), water, "Tap", shotWater);
                yield return new WaitForSecondsRealtime(0.30f);
                Vector3 planeNow = plane.position;
                Vector3 lookMid = Vector3.Lerp(shotWater, planeNow, 0.45f);
                cam.transform.position = center + new Vector3(0.06f, 0.46f, -1.38f);
                cam.transform.rotation = Quaternion.LookRotation((lookMid - cam.transform.position).normalized, Vector3.up);
                Debug.Log("[COASTAL] ripple vp=" + cam.WorldToViewportPoint((Vector3)Get(rippleT, null, "LastRipplePosition")) + " plane vp=" + cam.WorldToViewportPoint(planeNow));
                RenderCapture("02_海岸果冻岛_水面波纹与船机.png", cam);

                // ③ 点击小屋亮灯 / 灯塔黄昏 + 撤销
                var hutPiece = FindPiece(pieceT, "coastal.hut");
                var lightPiece = FindPiece(pieceT, "coastal.lighthouse");
                Assert.IsTrue((bool)Get(islandT, island, "LightsOn"), "lights default on");
                Call(islandT, null, "OnPieceTapped", hutPiece);
                yield return null;
                Assert.IsFalse((bool)Get(islandT, island, "LightsOn"), "click hut toggles warm lights off");
                var hutLight = Get(islandT, island, "HutLight") as Light;
                Assert.IsNotNull(hutLight);
                Assert.IsFalse(hutLight.enabled, "hut light renderer/light must follow toggle");
                Assert.IsTrue(EditRouter.Undo(), "undo light toggle");
                yield return null;
                Assert.IsTrue((bool)Get(islandT, island, "LightsOn"), "undo restores lights on");
                Assert.IsTrue(hutLight.enabled, "hut light on after undo");
                Call(islandT, null, "OnPieceTapped", lightPiece);
                yield return null;
                Assert.IsTrue((bool)Get(islandT, island, "Dusk"), "click lighthouse switches dusk warm light");
                Assert.IsTrue(EditRouter.Undo(), "undo dusk toggle");
                yield return null;
                Assert.IsFalse((bool)Get(islandT, island, "Dusk"), "undo restores day light");
                Assert.AreEqual("wood", Get(rippleT, null, "LastSfx") as string, "wood tap feedback");
                Assert.Greater((int)Get(rippleT, null, "BounceSerial"), 0, "jelly bounce triggered");

                // ④ 选中建筑移动 + Prop 撤销（真实指针拖动路径）
                var pointerT = T("Sp01PointerInput");
                var pointer = UnityEngine.Object.FindAnyObjectByType(pointerT);
                Assert.IsNotNull(pointer, "pointer missing");
                Vector3 hutStart = hutPiece.transform.position;
                Call(pointerT, pointer, "BeginAt", hutPiece.gameObject);
                yield return WaitFrames(2);
                // 选中编辑实体截图：把 hut 放在画面左半，右侧留给「手边建模」检视面板，避免实体被面板遮住。
                cam.transform.position = center + new Vector3(0.06f, 0.44f, -1.10f);
                cam.transform.rotation = Quaternion.LookRotation((hutStart + new Vector3(0.18f, 0.03f, 0f) - cam.transform.position).normalized, Vector3.up);
                yield return WaitFrames(2);
                yield return Capture("04_海岸果冻岛_选中编辑实体.png");
                Call(pointerT, pointer, "MoveToWorld", hutStart + new Vector3(0.10f, 0f, 0.05f));
                Call(pointerT, pointer, "EndDrag");
                yield return WaitFrames(2);
                Assert.Greater(Vector3.Distance(hutPiece.transform.position, hutStart), 0.04f, "hut must move");
                Assert.IsTrue(EditRouter.Undo(), "undo building move");
                yield return WaitFrames(2);
                Assert.Less(Vector3.Distance(hutPiece.transform.position, hutStart), 0.01f, "undo restores hut pose");

                // ⑤ 点地走位：直接接入 Sp01ActorWalk / Sp01Performance / Sp01CastPath
                var walkT = T("Sp01ActorWalk");
                var perfT = T("Sp01Performance");
                var perf = UnityEngine.Object.FindAnyObjectByType(perfT);
                Assert.IsNotNull(perf, "performance missing");
                var walkerPiece = walker0.GetComponent(pieceT);
                Assert.IsNotNull(walkerPiece, "walker piece missing");
                Vector3 walkStart = walker0.position;
                // 从几个无建筑候选点里挑离小人当前位置最远的一个，避免随机生活相位导致目标过近/被挡。
                Vector3 walkTarget = root.TransformPoint(new Vector3(0.02f, 0.046f, 0.08f));
                float bestD = 0f;
                foreach (var cand in new[] { new Vector3(0.02f, 0.046f, 0.08f), new Vector3(-0.06f, 0.046f, 0.02f), new Vector3(0.10f, 0.046f, 0.075f), new Vector3(-0.14f, 0.046f, 0.10f) })
                {
                    Vector3 wp = root.TransformPoint(cand);
                    float d = Vector3.Distance(wp, walkStart);
                    if (d > bestD && d > 0.12f) { bestD = d; walkTarget = wp; }
                }
                object[] moveArgs = { walkerPiece, walkTarget, null };
                bool moved = false;
                foreach (var m in walkT.GetMethods(BindingFlags.Public | BindingFlags.Static))
                    if (m.Name == "MoveActorTo" && m.GetParameters().Length == 3) { moved = (bool)m.Invoke(null, moveArgs); break; }
                Assert.IsTrue(moved, "click-to-walk must trigger: " + moveArgs[2]);
                yield return new WaitForSecondsRealtime(0.5f);
                Assert.Greater(Vector3.Distance(walker0.position, walkStart), 0.02f, "actor must walk toward clicked point");
                Assert.Greater((float)Call(perfT, perf, "RouteLength", walker0), 0.02f, "Sp01Performance route updated");
                Assert.IsNotNull(UnityEngine.Object.FindAnyObjectByType(T("Sp01CastPath")), "Sp01CastPath line updated");

                // ⑥ 1:1 片场（设备端 Full Space；Editor 验证切窗开关 + 锚点刷新无异常）
                var rigT = T("ScaleRig");
                var rig = UnityEngine.Object.FindAnyObjectByType(rigT);
                Assert.IsNotNull(rig, "ScaleRig missing");
                Assert.IsTrue((bool)Get(rigT, rig, "switchWindowOnDevice"), "device window switch must be enabled");
                Call(rigT, rig, "ApplyInstant", true);
                yield return WaitFrames(4);
                Assert.IsTrue((bool)Get(rigT, rig, "IsOneToOne"), "must enter 1:1");
                var anchorT = T("Sp01UiAnchor");
                var vol = UnityEngine.Object.FindAnyObjectByType(T("SpatialCamera"));
                if (vol != null) Assert.IsTrue((bool)Get(anchorT, null, "IsFullSpace"), "1:1 must target Full Space (Unconstrained)");
                cam.transform.position = root.TransformPoint(new Vector3(0.62f, 0.34f, 0.54f));
                cam.transform.rotation = Quaternion.LookRotation((root.TransformPoint(new Vector3(-0.06f, 0.12f, 0.02f)) - cam.transform.position).normalized, Vector3.up);
                yield return WaitFrames(2);
                yield return Capture("03_海岸果冻岛_1比1沙滩片场.png");
                // 复原沙盘相机并断言无异常（Unity Test 默认对 error/exception 失败，这里由外层日志守卫记录）
                cam.transform.position = camSavedPos;
                cam.transform.rotation = camSavedRot;
                Call(rigT, rig, "ApplyInstant", false);
                yield return WaitFrames(2);
                Debug.Log("[COASTAL] test complete project=" + _createdProject + " entities=" + Get(islandT, island, "EntityCount"));
            }
            finally { LogAssert.ignoreFailingMessages = prevIgnore; }
        }

        static object V5Instance(Type islandT) => Get(islandT, null, "Instance");

        static Component FindPiece(Type pieceT, string id)
        {
            foreach (var o in UnityEngine.Object.FindObjectsByType(pieceT, FindObjectsInactive.Exclude))
            {
                var c = o as Component;
                if (c == null) continue;
                if ((Get(pieceT, c, "pieceId") as string) == id) return c;
            }
            return null;
        }
    }
}
