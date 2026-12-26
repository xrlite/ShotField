using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using ShotField.RuntimeUI;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ShotField.Tests.PlayMode
{
    [TestFixture]
    public sealed class V5Step2PlayTests
    {
        const string OutDir = @"F:\pico\05_验证记录\2026-12\20261218_v5_rework";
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

        static IEnumerator WaitFrames(int n)
        {
            for (int i = 0; i < n; i++) yield return null;
        }

        static IEnumerator Capture(string fileName)
        {
            // batchmode PlayMode 下 WaitForEndOfFrame 可能永不触发，这里用普通帧 + Camera.Render 离屏抓帧。
            yield return null;
            var cam = Camera.main;
            Assert.IsNotNull(cam, "Camera.main missing for capture");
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
            Debug.Log("[V5STEP2] capture " + path);
        }

        static Component FindNodeCard(string prefix, string titleContains = null)
        {
            var pieceT = T("Sp01Piece");
            var all = UnityEngine.Object.FindObjectsByType(pieceT, FindObjectsInactive.Exclude);
            for (int i = 0; i < all.Length; i++)
            {
                var comp = all[i] as Component;
                if (comp == null) continue;
                string id = Get(pieceT, comp, "pieceId") as string;
                if (string.IsNullOrEmpty(id) || !id.StartsWith(prefix, StringComparison.Ordinal)) continue;
                if (!string.IsNullOrEmpty(titleContains))
                {
                    bool hit = false;
                    foreach (var tmp in comp.GetComponentsInChildren<TMP_Text>(true))
                        if (tmp != null && !string.IsNullOrEmpty(tmp.text) && tmp.text.Contains(titleContains)) { hit = true; break; }
                    if (!hit) continue;
                }
                return comp;
            }
            return null;
        }

        static int CountActiveWorldItems()
        {
            var itemT = T("Sp01WorldItem");
            return UnityEngine.Object.FindObjectsByType(itemT, FindObjectsInactive.Exclude).Length;
        }

        static bool IsUnderV5(Transform t)
        {
            for (var cur = t; cur != null; cur = cur.parent)
            {
                if (cur.name == "[V5EntryBar]" || cur.name == "[V5SpatialCanvasArc]" || cur.name == "[V5ObjectInspectorCard]")
                    return true;
            }
            return false;
        }

        [UnitySetUp]
        public IEnumerator SetUp()
        {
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
                else
                {
                    SceneManager.LoadSceneAsync("Assets/Scenes/SP01_Studio.unity", LoadSceneMode.Single);
                }
                yield return WaitFrames(4);
            }
            finally { LogAssert.ignoreFailingMessages = prev; }
        }

        [UnityTest]
        public IEnumerator Step2_SpatialCanvasInspectorPullUndo_AllPassAndCapturesProof()
        {
            var prevLog = LogAssert.ignoreFailingMessages;
            LogAssert.ignoreFailingMessages = true;
            try
            {
                yield return SceneManager.LoadSceneAsync("Assets/Scenes/SP01_Studio.unity", LoadSceneMode.Single);
                yield return WaitFrames(8);

                var projectsT = T("Sp01Projects");
                var chanT = T("Sp01SpatialChannel");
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
                Assert.IsNotNull(Camera.main, "Camera.main missing after project open");
                var rootT = T("Sp01Root");
                var root = Get(rootT, null, "Instance");
                Assert.IsNotNull(root, "Sp01Root not ready");

                var shellT = T("V5StudioShellBridge");
                var shell = UnityEngine.Object.FindAnyObjectByType(shellT);
                Assert.IsNotNull(shell, "V5StudioShellBridge must self-spawn");
                yield return WaitFrames(3);
                var canvasT = T("V5SpatialCanvasArc");
                var inspT = T("V5ObjectInspectorCard");
                var entT = T("V5ParametricEntity");
                var canvas = Get(shellT, shell, "Canvas");
                var inspector = Get(shellT, shell, "Inspector");
                Assert.IsNotNull(canvas, "V5 canvas missing");
                Assert.IsNotNull(inspector, "V5 inspector missing");

                // 1) 一句话离线生成：画布节点 + 沙盘参数化实体
                string aiNote = (string)Call(shellT, null, "Route", "ACT_V5_AI");
                yield return WaitFrames(6);
                Assert.IsTrue(aiNote.Contains("AI 设想片场") && !aiNote.Contains("失败"), "AI 设想片场 failed: " + aiNote);
                Assert.IsTrue((bool)Get(canvasT, canvas, "IsOpen"), "canvas must open after AI");
                Assert.GreaterOrEqual((int)Get(canvasT, canvas, "NodeCount"), 6, "canvas must contain plan nodes");
                var stageEntity = UnityEngine.Object.FindAnyObjectByType(entT) as Component;
                Assert.IsNotNull(stageEntity, "AI one-sentence must materialize parametric stage entity");

                // 2) 选中 Stage 节点 → 空间血缘光束 → 截图 1
                var stageCard = FindNodeCard("ACT_V5_NODE_node.stage.");
                Assert.IsNotNull(stageCard, "Stage node card missing");
                string stageCardId = Get(T("Sp01Piece"), stageCard, "pieceId") as string;
                Call(shellT, null, "Route", stageCardId);
                yield return WaitFrames(6);
                Assert.IsTrue((bool)Get(canvasT, canvas, "TetherActive"), "spatial tether must be active for selected Stage node");
                yield return Capture("20261218_V5Step5_01_弧面画布与空间血缘光束.png");

                // 3) 选中沙盘参数化实体 → 手边属性卡 → 实测倒角 + 阵列 → 截图 2
                var pointerT = T("Sp01PointerInput");
                var pointer = UnityEngine.Object.FindAnyObjectByType(pointerT);
                Assert.IsNotNull(pointer, "Sp01PointerInput missing");
                Assert.IsTrue((bool)Call(pointerT, pointer, "BeginAt", stageEntity.gameObject), "select parametric entity failed");
                yield return null;
                Call(pointerT, pointer, "CancelDrag");
                yield return WaitFrames(3);
                Assert.IsTrue((bool)Get(inspT, inspector, "Visible"), "inspector card must appear when sandbox entity selected");
                var resBefore = Get(entT, stageEntity, "LastResult");
                int vBefore = (int)Get(resBefore.GetType(), resBefore, "vertexCount");
                int tBefore = (int)Get(resBefore.GetType(), resBefore, "triangleCount");
                Call(shellT, null, "Route", "ACT_V5_BEVEL");
                yield return null;
                Call(shellT, null, "Route", "ACT_V5_BEVEL");
                yield return null;
                Call(shellT, null, "Route", "ACT_V5_BEVEL");
                yield return null;
                Call(shellT, null, "Route", "ACT_V5_ARRAY");
                yield return null;
                Call(shellT, null, "Route", "ACT_V5_ARRAY");
                yield return WaitFrames(4);
                var resAfter = Get(entT, stageEntity, "LastResult");
                int vAfter = (int)Get(resAfter.GetType(), resAfter, "vertexCount");
                int tAfter = (int)Get(resAfter.GetType(), resAfter, "triangleCount");
                var spec = Get(entT, stageEntity, "spec");
                float bevel = (float)Get(spec.GetType(), spec, "bevel");
                int arrayCount = (int)Get(spec.GetType(), spec, "arrayCount");
                Assert.Greater(bevel, 0f, "bevel must > 0 after command");
                Assert.AreEqual(3, arrayCount, "arrayCount must be 3 after two array commands");
                Assert.Greater(vAfter, vBefore, "3D geometry vertex count must grow after bevel+array");
                Assert.Greater(tAfter, tBefore, "3D geometry triangle count must grow after bevel+array");
                yield return Capture("20261218_V5Step5_02_打开属性卡.png");

                // 4) 属性卡其余操作与统一撤销：磁吸、色板、锁定、镜像、撤销
                string hexBefore = Get(entT, stageEntity, "colorHex") as string;
                Call(shellT, null, "Route", "ACT_V5_COLOR_1");
                yield return null;
                string hexAfter = Get(entT, stageEntity, "colorHex") as string;
                Assert.AreNotEqual(hexBefore, hexAfter, "palette color command must change color");
                Call(shellT, null, "Route", "ACT_V5_SNAP_GRID");
                yield return null;
                Assert.AreEqual("Grid", Get(shellT, shell, "SnapMode").ToString(), "snap mode Grid");
                Call(shellT, null, "Route", "ACT_V5_SNAP_SURFACE");
                yield return null;
                Assert.AreEqual("Surface", Get(shellT, shell, "SnapMode").ToString(), "snap mode Surface");
                Call(shellT, null, "Route", "ACT_V5_SNAP_GROUND");
                yield return null;
                Assert.AreEqual("Ground", Get(shellT, shell, "SnapMode").ToString(), "snap mode Ground");
                Call(shellT, null, "Route", "ACT_V5_LOCK");
                yield return null;
                Assert.IsTrue((bool)Get(entT, stageEntity, "locked"), "lock must set entity locked flag");
                string entityId = Get(entT, stageEntity, "EntityId") as string;
                var hsT = T("HarnessState");
                Assert.IsTrue((bool)Call(hsT, null, "IsHostEntityLocked", entityId), "Harness host lock must reflect entity lock");
                Call(shellT, null, "Route", "ACT_V5_LOCK");
                yield return null;
                Assert.IsFalse((bool)Get(entT, stageEntity, "locked"), "unlock must clear entity locked flag");
                Call(shellT, null, "Route", "ACT_V5_MIRROR");
                yield return WaitFrames(2);
                var specMirror = Get(entT, stageEntity, "spec");
                Assert.IsTrue((bool)Get(specMirror.GetType(), specMirror, "mirror"), "mirror must toggle on");
                Call(shellT, null, "Route", "ACT_V5_UNDO");
                yield return WaitFrames(2);
                var specUndo = Get(entT, stageEntity, "spec");
                Assert.IsFalse((bool)Get(specUndo.GetType(), specUndo, "mirror"), "one-click undo must restore mirror off");
                // 复位到单个浅色参数体，便于拉出对比截图观察沙盘实体增减。
                Call(shellT, null, "Route", "ACT_V5_COLOR_2");
                yield return null;
                Call(shellT, null, "Route", "ACT_V5_ARRAY");
                yield return null;
                Call(shellT, null, "Route", "ACT_V5_BEVEL");
                yield return null;

                // 按钮文字溢出与遮挡体检（属性卡 + 画布 + 入口条同时可见）
                AuditV5LabelsAndOverlap();
                Call(shellT, null, "Route", "ACT_V5_INSP_CLOSE");
                yield return WaitFrames(2);
                Assert.IsFalse((bool)Get(inspT, inspector, "Visible"), "inspector close must hide card");

                // 5) 从画布 Subject 节点拉出实体到沙盘 + 一键撤销前后对比 → 截图 3
                int countBefore = CountActiveWorldItems();
                yield return Capture("20261218_V5Step5_03a_拉出前.png");
                var subjectCard = FindNodeCard("ACT_V5_NODE_node.subject.", "雨伞");
                Assert.IsNotNull(subjectCard, "Umbrella Subject node card missing");
                string subjectCardId = Get(T("Sp01Piece"), subjectCard, "pieceId") as string;
                string pullNote = (string)Call(shellT, null, "Route", subjectCardId);
                yield return WaitFrames(5);
                Assert.IsTrue(pullNote.Contains("已从画布拉出"), "pull note: " + pullNote);
                Assert.AreEqual(countBefore + 1, CountActiveWorldItems(), "pull must instantiate one new sandbox entity");
                yield return Capture("20261218_V5Step5_03b_拉出后.png");
                string undoNote = (string)Call(shellT, null, "Route", "ACT_V5_UNDO");
                yield return WaitFrames(5);
                Assert.AreEqual(countBefore, CountActiveWorldItems(), "one-click undo must remove pulled entity: " + undoNote);
                yield return Capture("20261218_V5Step5_03c_撤销后.png");

                // 6) 一键走入 CameraShot 机位 1:1 取景并回到沙盘；画布收起/展开
                var shotCard = FindNodeCard("ACT_V5_NODE_node.camerashot.");
                Assert.IsNotNull(shotCard, "CameraShot node card missing");
                string shotCardId = Get(T("Sp01Piece"), shotCard, "pieceId") as string;
                string stepNote = (string)Call(shellT, null, "Route", shotCardId);
                yield return WaitFrames(5);
                Assert.IsTrue((bool)Get(rootT, root, "IsOneToOne"), "step into node must enter 1:1: " + stepNote);
                var siteT = T("Sp01OnSite");
                var site = UnityEngine.Object.FindAnyObjectByType(siteT);
                Assert.IsTrue((bool)Get(siteT, site, "Inside"), "OnSite must be inside after step into node");
                var chan2 = UnityEngine.Object.FindAnyObjectByType(chanT);
                Call(chanT, chan2, "HandleActionTap", "ACT_ONSITE");
                yield return WaitFrames(6);
                Assert.IsFalse((bool)Get(rootT, root, "IsOneToOne"), "exit site must return to sandbox scale");
                Assert.IsFalse((bool)Get(siteT, site, "Inside"), "exit site must clear Inside");
                Call(shellT, null, "Route", "ACT_V5_CANVAS");
                yield return WaitFrames(3);
                Assert.IsFalse((bool)Get(canvasT, canvas, "IsOpen"), "canvas toggle must collapse");
                Call(shellT, null, "Route", "ACT_V5_CANVAS");
                yield return WaitFrames(3);
                Assert.IsTrue((bool)Get(canvasT, canvas, "IsOpen"), "canvas toggle must reopen");
            }
            finally { LogAssert.ignoreFailingMessages = prevLog; }
        }

        static void AuditV5LabelsAndOverlap()
        {
            foreach (var rootName in new[] { "[V5SpatialCanvasArc]", "[V5ObjectInspectorCard]" })
            {
                var rootGo = GameObject.Find(rootName);
                if (rootGo == null) continue;
                Assert.AreEqual(0, rootGo.GetComponentsInChildren<LineRenderer>(true).Length,
                    "SpatialAdapter 6.3 不支持 LineRenderer，V5 连线必须用预导出块线段：" + rootName);
            }
            int labels = 0;
            foreach (var tmp in UnityEngine.Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Exclude))
            {
                if (tmp == null || !IsUnderV5(tmp.transform)) continue;
                if (string.IsNullOrWhiteSpace(tmp.text)) continue;
                labels++;
                Assert.IsFalse(tmp.isTextOverflowing, "V5 text overflow: '" + tmp.text + "' on " + tmp.transform.parent?.name);
            }
            Assert.Greater(labels, 10, "V5 labels must exist for audit");

            var polys = new List<(string name, Vector2[] poly)>();
            var cam = Camera.main;
            foreach (var rootName in new[] { "[V5EntryBar]", "[V5SpatialCanvasArc]", "[V5ObjectInspectorCard]", "Sp01ToolRail" })
            {
                var root = GameObject.Find(rootName);
                if (root == null) continue;
                foreach (var bc in root.GetComponentsInChildren<BoxCollider>(false))
                {
                    if (bc == null || !bc.enabled) continue;
                    if (!TryViewportQuad(cam, bc, out var poly)) continue;
                    polys.Add((bc.name + "@" + rootName, poly));
                }
            }
            for (int i = 0; i < polys.Count; i++)
            {
                for (int j = i + 1; j < polys.Count; j++)
                {
                    float area = PolygonOverlapArea(polys[i].poly, polys[j].poly);
                    Assert.Less(area, 0.0008f, "V5 UI overlap: " + polys[i].name + " vs " + polys[j].name + " area=" + area.ToString("F4"));
                }
            }
        }

        static bool TryViewportQuad(Camera cam, BoxCollider bc, out Vector2[] poly)
        {
            poly = null;
            if (cam == null || bc == null) return false;
            var t = bc.transform;
            Vector3 c = bc.center, h = bc.size * 0.5f;
            var pts = new Vector2[4];
            for (int i = 0; i < 4; i++)
            {
                Vector3 local = c + new Vector3((i & 1) == 0 ? -h.x : h.x, (i & 2) == 0 ? -h.y : h.y, -h.z);
                Vector3 vp = cam.WorldToViewportPoint(t.TransformPoint(local));
                if (vp.z <= 0.01f) return false;
                pts[i] = new Vector2(vp.x, vp.y);
            }
            // 按中心排序成 CCW 凸四边形，便于裁剪求交。
            Vector2 center = (pts[0] + pts[1] + pts[2] + pts[3]) * 0.25f;
            Array.Sort(pts, (a, b) => Mathf.Atan2(a.y - center.y, a.x - center.x).CompareTo(Mathf.Atan2(b.y - center.y, b.x - center.x)));
            poly = pts;
            return true;
        }

        static float PolygonOverlapArea(Vector2[] subject, Vector2[] clip)
        {
            if (subject == null || clip == null) return 0f;
            var output = new List<Vector2>(subject);
            for (int i = 0; i < clip.Length && output.Count > 0; i++)
            {
                Vector2 a = clip[i], b = clip[(i + 1) % clip.Length];
                var input = output;
                output = new List<Vector2>();
                for (int j = 0; j < input.Count; j++)
                {
                    Vector2 p = input[j], q = input[(j + 1) % input.Count];
                    bool pin = Cross(b - a, p - a) >= 0f;
                    bool qin = Cross(b - a, q - a) >= 0f;
                    if (pin) output.Add(p);
                    if (pin != qin)
                    {
                        float t = Cross(b - a, p - a) / (Cross(b - a, p - a) - Cross(b - a, q - a));
                        output.Add(p + (q - p) * t);
                    }
                }
            }
            if (output.Count < 3) return 0f;
            float area = 0f;
            for (int i = 0; i < output.Count; i++)
            {
                Vector2 p = output[i], q = output[(i + 1) % output.Count];
                area += Cross(p, q);
            }
            return Mathf.Abs(area) * 0.5f;
        }

        static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
    }
}
