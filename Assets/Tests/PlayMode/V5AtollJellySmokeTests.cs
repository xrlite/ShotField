using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using ShotField.Core;
using ShotField.RuntimeUI;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ShotField.Tests.PlayMode
{
    [TestFixture]
    public sealed class V5AtollJellySmokeTests
    {
        const string OutDir = @"F:\pico\05_验证记录\2026-12\20261218_atoll_jelly";
        string _createdProject;
        object _priorOfflineChoice;
        bool _restoredChoice;

        static Type T(string n)
        {
            var t = PlayModeTestHelpers.FindTypeByName(n);
            Assert.IsNotNull(t, "Missing type " + n);
            return t;
        }
        static object Get(Type t, object o, string n)
        {
            var p = t.GetProperty(n, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static);
            if (p != null) return p.GetValue(o);
            var f = t.GetField(n, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static);
            return f != null ? f.GetValue(o) : null;
        }
        static object Call(Type t, object o, string n, params object[] args)
        {
            foreach (var m in t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance))
                if (m.Name == n && m.GetParameters().Length == (args != null ? args.Length : 0)) return m.Invoke(o, args);
            Assert.Fail("Missing method " + t.Name + "." + n);
            return null;
        }
        static IEnumerator WaitFrames(int n) { for (int i = 0; i < n; i++) yield return null; }
        static IEnumerator WaitUntil(Func<bool> c, float timeout, string what)
        {
            float dl = Time.realtimeSinceStartup + timeout;
            while (!c() && Time.realtimeSinceStartup < dl) yield return null;
            Assert.IsTrue(c(), "超时 " + timeout + "s：" + what);
        }
        static Component FindPiece(Type pieceT, string id)
        {
            foreach (var o in UnityEngine.Object.FindObjectsByType(pieceT, FindObjectsInactive.Exclude))
            {
                var c = o as Component;
                if (c != null && (Get(pieceT, c, "pieceId") as string) == id) return c;
            }
            return null;
        }
        static void Capture(string file, Camera cam)
        {
            var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32);
            var prev = cam.targetTexture; var pa = RenderTexture.active;
            cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt;
            var tex = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); tex.Apply();
            cam.targetTexture = prev; RenderTexture.active = pa;
            Directory.CreateDirectory(OutDir);
            string path = Path.Combine(OutDir, file);
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.Destroy(rt); UnityEngine.Object.Destroy(tex);
            Debug.Log("[ATOLL] capture " + path);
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
                    if (!(bool)Get(projectsT, null, "Home")) Call(projectsT, null, "Open", "home");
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
        public IEnumerator AtollJelly_Load_Proportion_Ripple_Light_Edit_AndOneToOne_AllPass()
        {
            LogAssert.ignoreFailingMessages = true;
            yield return SceneManager.LoadSceneAsync("Assets/Scenes/SP01_Studio.unity", LoadSceneMode.Single);
            yield return WaitFrames(8);
            var projectsT = T("Sp01Projects");
            var chanT = T("Sp01SpatialChannel");
            var islandT = T("V5AtollJellyCase");
            var pieceT = T("Sp01Piece");
            var channel = UnityEngine.Object.FindAnyObjectByType(chanT);
            Assert.IsNotNull(channel, "SpatialChannel missing");
            Call(chanT, channel, "HandleActionTap", "ACT_PROJECT_atoll");
            yield return WaitFrames(4);
            float deadline = Time.realtimeSinceStartup + 20f;
            while ((bool)Get(projectsT, null, "Home") && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.IsFalse((bool)Get(projectsT, null, "Home"), "must leave home");
            _createdProject = Get(projectsT, null, "CurrentId") as string;
            yield return WaitUntil(() => Get(islandT, null, "Instance") != null && (bool)Get(islandT, Get(islandT, null, "Instance"), "Built"), 20f, "atoll built");
            var island = Get(islandT, null, "Instance");
            yield return WaitFrames(4);
            Assert.AreEqual(4, Convert.ToInt32(Get(islandT, island, "LayerCount")), "4 strata layers");
            Assert.AreEqual(8, Convert.ToInt32(Get(islandT, island, "PalmCount")), "8 palms");
            Assert.AreEqual(6, Convert.ToInt32(Get(islandT, island, "VillaCount")), "6 villas");
            Assert.AreEqual(8, Convert.ToInt32(Get(islandT, island, "CoralCount")), "8 coral reefs");
            Assert.AreEqual(2, Convert.ToInt32(Get(islandT, island, "ActorCount")), "2 user.actor.* actors");
            Assert.GreaterOrEqual(Convert.ToInt32(Get(islandT, island, "EntityCount")), 20, "independent editable pieces");
            for (int i = 0; i < 8; i++) Assert.IsNotNull(FindPiece(pieceT, "atoll.palm." + i), "palm piece " + i);
            for (int i = 0; i < 5; i++) Assert.IsNotNull(FindPiece(pieceT, "atoll.villa." + i), "villa piece " + i);
            Assert.IsNotNull(FindPiece(pieceT, "atoll.villa.main"), "main villa");
            Assert.IsNotNull(FindPiece(pieceT, "atoll.plane"), "seaplane piece");
            Assert.IsNotNull(FindPiece(pieceT, "atoll.boat"), "boat piece");
            Assert.GreaterOrEqual(Convert.ToInt32(Get(islandT, island, "WalkColliderCount")), 3, "sand + boardwalk + main deck colliders");

            // 演员脚底贴合 & 1:20 身高
            var root = (Transform)Get(islandT, island, "WorldRoot");
            var stage = root.parent;
            float stageScale = Mathf.Max(.01f, stage.lossyScale.x);
            for (int i = 0; i < 2; i++)
            {
                var actor = Call(islandT, island, "ActorAt", i) as Transform;
                Assert.IsNotNull(actor, "actor " + i + " missing");
                Assert.IsTrue(actor.localPosition.y > .065f && actor.localPosition.y < .085f, "actor foot should sit on ground, y=" + actor.localPosition.y);
                float minY = float.MaxValue, maxY = float.MinValue;
                foreach (var r in actor.GetComponentsInChildren<Renderer>(true))
                {
                    if (r == null) continue;
                    minY = Mathf.Min(minY, r.bounds.min.y); maxY = Mathf.Max(maxY, r.bounds.max.y);
                }
                float heightLocal = (maxY - minY) / stageScale;
                Assert.IsTrue(heightLocal > .06f && heightLocal < .11f, "actor height should be ~0.085 local, actual=" + heightLocal.ToString("F3"));
            }

            // 水上飞机周期位移 > 0
            var plane = Get(islandT, island, "PlaneTransform") as Transform;
            Assert.IsNotNull(plane, "plane transform missing");
            Vector3 p0 = plane.localPosition;
            yield return new WaitForSecondsRealtime(1.1f);
            Assert.Greater(Vector3.Distance(plane.localPosition, p0), 0.01f, "seaplane must move on schedule");

            // 瀑布点水 → 波纹
            var rippleT = T("V5WaterRippleAndBounce");
            int serial = Convert.ToInt32(Get(rippleT, null, "RippleSerial"));
            var water = Get(islandT, island, "Water");
            Vector3 hit = root.TransformPoint(new Vector3(-0.05f, 0.05f, -0.30f));
            Call(water.GetType(), water, "Tap", hit);
            yield return null;
            Assert.Greater(Convert.ToInt32(Get(rippleT, null, "RippleSerial")), serial, "water ripple spawned");
            Assert.Greater(Convert.ToInt32(Get(rippleT, null, "ActiveRipples")), 0, "active ripple");
            Assert.AreEqual("water", Get(rippleT, null, "LastSfx") as string, "water sfx");

            // 点击别墅亮灯 + 果冻反馈
            var villa = FindPiece(pieceT, "atoll.villa.0");
            Assert.IsNotNull(villa, "villa0 missing");
            var lamp = Call(islandT, island, "VillaLightAt", 0) as Light;
            Assert.IsNotNull(lamp, "villa light missing");
            Assert.IsFalse(lamp.enabled, "villa light default off");
            int bounce = Convert.ToInt32(Get(rippleT, null, "BounceSerial"));
            Assert.IsTrue((bool)Call(islandT, null, "OnPieceTapped", villa), "villa tap handled");
            yield return null;
            Assert.IsTrue(lamp.enabled, "villa light on after tap");
            Assert.AreEqual("wood", Get(rippleT, null, "LastSfx") as string, "wood sfx");
            Assert.Greater(Convert.ToInt32(Get(rippleT, null, "BounceSerial")), bounce, "jelly bounce triggered");

            // 独立实体编辑：换色 + 移动 + 撤销
            string paint = (string)Call(islandT, island, "Edit", villa, "ACT_V5_ATOLL_COLOR");
            Assert.IsTrue(paint.Contains("换色"), "villa color edit: " + paint);
            var pointerT = T("Sp01PointerInput");
            var pointer = UnityEngine.Object.FindAnyObjectByType(pointerT);
            Vector3 beforeMove = villa.transform.position;
            Call(pointerT, pointer, "BeginAt", villa.gameObject);
            yield return null;
            Call(pointerT, pointer, "MoveToWorld", beforeMove + new Vector3(.06f, 0f, .04f));
            Call(pointerT, pointer, "EndDrag");
            yield return WaitFrames(2);
            Assert.Greater(Vector3.Distance(villa.transform.position, beforeMove), 0.02f, "villa movable");
            var shellT = T("V5StudioShellBridge");
            var shell = UnityEngine.Object.FindAnyObjectByType(shellT);
            Call(shellT, shell, "UndoLastStep");
            yield return WaitFrames(2);
            Assert.Less(Vector3.Distance(villa.transform.position, beforeMove), 0.02f, "villa move undo");

            // 3 张沙盘截图
            var cam = Camera.main;
            var savedPos = cam.transform.position; var savedRot = cam.transform.rotation;
            Vector3 center = root.TransformPoint(new Vector3(0f, .03f, 0f));
            cam.transform.position = center + new Vector3(.34f, .86f, -1.82f);
            cam.transform.rotation = Quaternion.LookRotation((center - cam.transform.position).normalized, Vector3.up);
            yield return WaitFrames(2);
            Capture("01_果冻泻湖岛_沙盘切块全景.png", cam);
            Vector3 lagoon = root.TransformPoint(new Vector3(-.10f, .06f, -.38f));
            cam.transform.position = center + new Vector3(.06f, .52f, -1.28f);
            cam.transform.rotation = Quaternion.LookRotation((lagoon - cam.transform.position).normalized, Vector3.up);
            yield return WaitFrames(2);
            Capture("02_果冻泻湖岛_水上飞机与珊瑚礁近景.png", cam);
            Vector3 actorsMid = root.TransformPoint(new Vector3(-.12f, .115f, .10f));
            cam.transform.position = center + new Vector3(-.12f, .15f, -.68f);
            cam.transform.rotation = Quaternion.LookRotation((actorsMid - cam.transform.position).normalized, Vector3.up);
            yield return WaitFrames(2);
            Capture("03_果冻泻湖岛_演员沙滩栈桥比例特写.png", cam);

            // 1:1 木栈桥沉浸视角 + 开拍/保存无异常
            var rigT = T("ScaleRig");
            var rig = UnityEngine.Object.FindAnyObjectByType(rigT);
            Assert.IsNotNull(rig, "ScaleRig missing");
            Call(rigT, rig, "ApplyInstant", true);
            yield return WaitFrames(4);
            Assert.IsTrue((bool)Get(rigT, rig, "IsOneToOne"), "enter 1:1");
            object[] viewArgs = { Vector3.zero, Vector3.zero };
            islandT.GetMethod("BridgeView").Invoke(island, viewArgs);
            Vector3 eye = (Vector3)viewArgs[0], look = (Vector3)viewArgs[1];
            cam.transform.position = eye;
            cam.transform.rotation = Quaternion.LookRotation((look - eye).normalized, Vector3.up);
            yield return WaitFrames(2);
            Capture("04_果冻泻湖岛_1比1木栈桥沉浸视角.png", cam);
            Call(chanT, channel, "HandleActionTap", "ACT_START");
            yield return new WaitForSecondsRealtime(.25f);
            Call(chanT, channel, "HandleActionTap", "ACT_STOP");
            yield return WaitFrames(2);
            string takeMsg = Get(chanT, channel, "LastFeedback") as string ?? "";
            Assert.IsFalse(takeMsg.Contains("失败"), "1:1 take should not fail: " + takeMsg);
            string saveMsg = (string)Call(T("Sp01TakeDirector"), UnityEngine.Object.FindAnyObjectByType(T("Sp01TakeDirector")), "SaveBoth");
            Assert.IsFalse(string.IsNullOrEmpty(saveMsg) || saveMsg.Contains("失败"), "save should not fail: " + saveMsg);
            cam.transform.position = savedPos; cam.transform.rotation = savedRot;
            Call(rigT, rig, "ApplyInstant", false);
            yield return WaitFrames(2);
            Debug.Log("[ATOLL] test complete project=" + _createdProject + " entities=" + Get(islandT, island, "EntityCount"));
        }
    }
}
