using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using ShotField.Core;
using ShotField.RuntimeUI;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.TestTools;

namespace ShotField.Tests.PlayMode
{
    /// <summary>
    /// Step 6 验收（v03 四大片场实操模块）：
    /// ① 物理道具持物/传递/松手掉落/撤销；② 带骨与无骨 GLB 自由换人；
    /// ③ 30Hz 动作录制、锁定搭戏、裁剪/倍速/去抖/原稿与 .anim 导出；④ 全画幅与混合制片交接包。
    /// </summary>
    [TestFixture]
    public sealed class V5Step6StageWorkflowTests
    {
        const string OutDir = @"F:\pico\05_验证记录\2026-12";
        string _createdProject;
        object _priorOfflineChoice;
        bool _restoredChoice;
        bool _priorIgnoreLogs;
        string _stamp;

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

        static void SetField(Type t, object target, string name, object value)
        {
            var f = t.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static);
            Assert.IsNotNull(f, "Missing field " + t.Name + "." + name);
            f.SetValue(target, value);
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

        static IEnumerator WaitUntil(Func<bool> cond, float timeout, string what)
        {
            float deadline = Time.realtimeSinceStartup + timeout;
            while (!cond() && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.IsTrue(cond(), "超时 " + timeout + "s 未满足：" + what);
        }

        static string PieceIdOf(Component obj)
        {
            if (obj == null) return null;
            var pieceT = T("Sp01Piece");
            var piece = obj.GetComponent(pieceT);
            if (piece == null && obj.GetType() == pieceT) piece = obj;
            if (piece == null) return null;
            return Get(pieceT, piece, "pieceId") as string;
        }

        static Component FindPiece(string pieceId)
        {
            var pieceT = T("Sp01Piece");
            foreach (var o in UnityEngine.Object.FindObjectsByType(pieceT, FindObjectsInactive.Exclude))
            {
                var p = o as Component;
                if (p != null && (Get(pieceT, p, "pieceId") as string) == pieceId) return p;
            }
            return null;
        }

        static List<Component> FindUserItems(string prefix)
        {
            var list = new List<Component>();
            var itemT = T("Sp01WorldItem");
            foreach (var o in UnityEngine.Object.FindObjectsByType(itemT, FindObjectsInactive.Exclude))
            {
                var c = o as Component;
                if (c == null) continue;
                string id = PieceIdOf(c);
                if (!string.IsNullOrEmpty(id) && id.StartsWith(prefix, StringComparison.Ordinal)) list.Add(c);
            }
            list.Sort((a, b) => string.CompareOrdinal(PieceIdOf(a), PieceIdOf(b)));
            return list;
        }

        static Component FindPropItem()
        {
            var all = FindUserItems("user.prop.");
            Component fallback = null;
            foreach (var c in all)
            {
                string source = Get(c.GetType(), c, "Source") as string;
                if (string.IsNullOrEmpty(source) || source == "ground" || source == "camera") continue;
                if (source == "umbrella" || source == "bag" || source == "phone") return c;
                if (fallback == null) fallback = c;
            }
            return fallback;
        }

        static string GetString(object target, Type t, string name) => Get(t, target, name) as string;

        static bool Viewport169(Camera cam, Vector3 world, out Vector2 vp)
        {
            vp = default;
            if (cam == null) return false;
            Vector3 local = cam.transform.InverseTransformPoint(world);
            if (local.z <= 0.01f) return false;
            float tan = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float yn = local.y / (local.z * tan);
            float xn = local.x / (local.z * tan * 16f / 9f);
            vp = new Vector2(0.5f + xn * 0.5f, 0.5f + yn * 0.5f);
            return true;
        }

        static void AuditPanelLayout(Transform root, string label, float halfW, float halfH)
        {
            Assert.IsNotNull(root, label + " root missing");
            foreach (var tmp in root.GetComponentsInChildren<TMP_Text>(false))
            {
                if (tmp == null || !tmp.enabled || string.IsNullOrWhiteSpace(tmp.text)) continue;
                Assert.IsFalse(tmp.isTextOverflowing, label + " 文案溢出: " + tmp.text);
            }
            var boxes = new List<(string name, Rect rect)>();
            foreach (var bc in root.GetComponentsInChildren<BoxCollider>(false))
            {
                var piece = bc.GetComponent(T("Sp01Piece"));
                if (piece == null) continue;
                string id = PieceIdOf(piece);
                if (string.IsNullOrEmpty(id)) continue;
                Vector3 c = root.InverseTransformPoint(bc.transform.TransformPoint(bc.center));
                var rect = new Rect(c.x - bc.size.x * .5f, c.y - bc.size.y * .5f, bc.size.x, bc.size.y);
                Assert.IsTrue(rect.xMin >= -halfW - .002f && rect.xMax <= halfW + .002f,
                    label + " 按钮横向越界: " + id + " [" + rect.xMin.ToString("F3") + "," + rect.xMax.ToString("F3") + "]");
                Assert.IsTrue(rect.yMin >= -halfH - .002f && rect.yMax <= halfH + .002f,
                    label + " 按钮纵向越界: " + id + " [" + rect.yMin.ToString("F3") + "," + rect.yMax.ToString("F3") + "]");
                boxes.Add((id, rect));
            }
            Assert.Greater(boxes.Count, 0, label + " 没有可审计按钮");
            for (int i = 0; i < boxes.Count; i++)
                for (int j = i + 1; j < boxes.Count; j++)
                {
                    var a = boxes[i].rect; var b = boxes[j].rect;
                    float ox = Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin);
                    float oy = Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin);
                    Assert.IsFalse(ox > .001f && oy > .001f,
                        label + " 按钮重叠: " + boxes[i].name + " vs " + boxes[j].name + " ox=" + ox.ToString("F4") + " oy=" + oy.ToString("F4"));
                }
            Debug.Log("[V5STEP6] layout ok " + label + " buttons=" + boxes.Count);
        }

        static IEnumerator Capture(string fileName)
        {
            yield return null;
            var cam = Camera.main;
            Assert.IsNotNull(cam, "Camera.main missing");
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
            Debug.Log("[V5STEP6] capture " + path);
        }

        IEnumerator EnterIdeaProject()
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
            yield return WaitFrames(10);
            var itemT = T("Sp01WorldItem");
            deadline = Time.realtimeSinceStartup + 12f;
            while (FindUserItems("user.actor.").Count == 0 && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.GreaterOrEqual(FindUserItems("user.actor.").Count, 1, "种子演员缺失");
            var shellT = T("V5StudioShellBridge");
            var shell = UnityEngine.Object.FindAnyObjectByType(shellT);
            Assert.IsNotNull(shell, "V5StudioShellBridge missing");
            deadline = Time.realtimeSinceStartup + 5f;
            while (Get(shellT, shell, "Motion") == null && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.IsNotNull(Get(shellT, shell, "Motion"), "V5ActorMotionEditorPanel missing");
            yield return WaitFrames(2);
        }

        IEnumerator SelectPiece(Component target)
        {
            var pointerT = T("Sp01PointerInput");
            var pointer = UnityEngine.Object.FindAnyObjectByType(pointerT);
            Assert.IsNotNull(pointer, "pointer missing");
            Assert.IsTrue((bool)Call(pointerT, pointer, "BeginAt", target.gameObject), "选中失败: " + PieceIdOf(target));
            yield return null;
            Call(pointerT, pointer, "CancelDrag");
            yield return WaitFrames(2);
            var shellT = T("V5StudioShellBridge");
            var shell = UnityEngine.Object.FindAnyObjectByType(shellT);
            var selected = Get(shellT, shell, "SelectedPiece") as Component;
            Assert.IsNotNull(selected, "SelectedPiece 为空");
            Assert.AreEqual(PieceIdOf(target), PieceIdOf(selected), "选中的不是目标物件");
        }

        static string Route(string command)
        {
            return (string)Call(T("V5StudioShellBridge"), null, "Route", command);
        }

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _priorIgnoreLogs = LogAssert.ignoreFailingMessages;
            LogAssert.ignoreFailingMessages = true;
            _stamp = DateTime.Now.ToString("yyyyMMdd_HHmm");
            var guideT = PlayModeTestHelpers.FindTypeByName("Sp01GuideCard");
            var choice = guideT?.GetField("offlineChoice", BindingFlags.NonPublic | BindingFlags.Static);
            if (choice != null)
            {
                _priorOfflineChoice = choice.GetValue(null);
                choice.SetValue(null, true);
                _restoredChoice = true;
            }
            LabFeatureFlags.SetOfflineDemo(true);
            GUIUtility.systemCopyBuffer = "";
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            var prev = LogAssert.ignoreFailingMessages;
            LogAssert.ignoreFailingMessages = true;
            try
            {
                var shellT = PlayModeTestHelpers.FindTypeByName("V5StudioShellBridge");
                if (shellT != null)
                {
                    var shell = UnityEngine.Object.FindAnyObjectByType(shellT);
                    if (shell != null)
                    {
                        Call(shellT, shell, "Route", "ACT_V5_ACT_CLOSE");
                        Call(shellT, shell, "Route", "ACT_V5_PROP_UNDO");
                        Call(shellT, shell, "Route", "ACT_V5_TOP_CLOSE");
                        GUIUtility.systemCopyBuffer = "";
                    }
                }
                var sessionT = PlayModeTestHelpers.FindTypeByName("Sp01Session");
                var hostT = PlayModeTestHelpers.FindTypeByName("Sp01WorkspaceHost");
                var modeT = hostT != null ? hostT.GetNestedType("Mode", BindingFlags.Public | BindingFlags.NonPublic) : null;
                if (sessionT != null && modeT != null)
                    SetField(sessionT, null, "Layout", Enum.Parse(modeT, "Scene"));
                var wt = PlayModeTestHelpers.FindTypeByName("V5ProductionAspectAndDeliver");
                if (wt != null)
                {
                    var exT = PlayModeTestHelpers.FindTypeByName("Sp01ExportBridge");
                    var ex = UnityEngine.Object.FindAnyObjectByType(exT);
                    if (ex != null) Call(wt, null, "Apply", ex);
                }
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

        // ===== ① 物理道具：持物 → 传递 → 松手掉落 → 撤销 → 握力无手柄触发掉落 =====
        [UnityTest]
        public IEnumerator Step6_01_PhysicalProp_Grab_Pass_Drop_Undo_AndGripZeroDrops()
        {
            LogAssert.ignoreFailingMessages = true;
            yield return EnterIdeaProject();
            var shellT = T("V5StudioShellBridge");
            var shell = UnityEngine.Object.FindAnyObjectByType(shellT);
            var motionT = T("V5ActorMotionEditorPanel");
            var motion = Get(shellT, shell, "Motion");

            var prop = FindPropItem();
            Assert.IsNotNull(prop, "种子道具缺失（需 user.prop.* 非 ground/camera）");
            string propId = PieceIdOf(prop);
            Vector3 beforePos = prop.transform.position;
            Quaternion beforeRot = prop.transform.rotation;
            Debug.Log("[V5STEP6] prop=" + propId + " source=" + (GetString(prop, prop.GetType(), "Source") ?? "") + " pos=" + beforePos.ToString("F3"));
            yield return WaitFrames(4);
            yield return Capture(_stamp + "_Editor_沙盘正常态.png");

            yield return SelectPiece(prop);
            string opened = Route("ACT_V5_ACT_EDIT");
            yield return WaitFrames(2);
            Assert.IsTrue((bool)Get(motionT, motion, "IsOpen"), "片场工具面板未打开: " + opened);
            Assert.IsTrue(opened.Contains("当前道具"), "打开面板时未识别选中道具: " + opened);
            Assert.IsNotNull(Get(motionT, motion, "prop"), "Motion.prop 未绑定");

            var interactT = T("V5PhysicalPropInteract");
            var interact = prop.GetComponent(interactT);
            Assert.IsNotNull(interact, "道具缺少 V5PhysicalPropInteract");
            var stageT = T("Sp01PropStage");

            // 1) 持物：保持持物状态并随右手挂点
            string grab = Route("ACT_V5_PROP_GRAB");
            yield return WaitFrames(2);
            Assert.AreEqual("已持物", grab, "ACT_V5_PROP_GRAB 失败: " + grab);
            Assert.AreEqual("HeldByActor", Get(interactT, interact, "State").ToString(), "GRAB 后应保持 HeldByActor");
            var holder = Get(interactT, interact, "Holder") as Component;
            Assert.IsNotNull(holder, "GRAB 后 Holder 为空");
            var swapperT = T("V5CharacterSwapper");
            string holderActorId = GetString(holder, swapperT, "Id");
            var right = (Transform)Get(swapperT, holder, "Right");
            Assert.IsNotNull(right, "持物演员缺少右手挂点");
            Assert.Less(Quaternion.Angle(prop.transform.rotation, right.rotation), 1.5f, "持物后朝向未吸附到右手挂点");
            Vector3 heldByFirst = prop.transform.position;
            Debug.Log("[V5STEP6] grab holder=" + holderActorId + " hand=" + right.position.ToString("F3") + " prop=" + heldByFirst.ToString("F3"));

            // 2) 传递：传给下一演员并保持挂载
            string pass = Route("ACT_V5_PROP_PASS");
            yield return WaitFrames(2);
            Assert.IsTrue(pass.StartsWith("已传给"), "ACT_V5_PROP_PASS 失败: " + pass);
            var receiver = Get(interactT, interact, "Holder") as Component;
            Assert.IsNotNull(receiver, "PASS 后 Holder 为空");
            string receiverActorId = GetString(receiver, swapperT, "Id");
            Assert.AreNotEqual(holderActorId, receiverActorId, "PASS 后仍由原演员持有");
            Assert.AreEqual("HeldByActor", Get(interactT, interact, "State").ToString(), "PASS 后应保持 HeldByActor");
            var receiverRight = (Transform)Get(swapperT, receiver, "Right");
            Assert.IsNotNull(receiverRight, "接收演员缺少右手挂点");
            Assert.Less(Quaternion.Angle(prop.transform.rotation, receiverRight.rotation), 1.5f, "PASS 后朝向未吸附到接收演员右手");
            Assert.Greater(Vector3.Distance(heldByFirst, prop.transform.position), 0.005f, "PASS 后道具位置未跟随新持有者手部");
            yield return WaitFrames(2);
            Assert.AreEqual(receiver, Get(interactT, interact, "Holder") as Component, "PASS 挂载关系未保持");
            Debug.Log("[V5STEP6] pass " + holderActorId + " -> " + receiverActorId + " prop=" + prop.transform.position.ToString("F3"));

            // 3) 松手：自由落体、碰撞停稳并写入 PropMoveRecord
            var stage = UnityEngine.Object.FindAnyObjectByType(stageT, FindObjectsInactive.Include);
            Assert.IsNotNull(stage, "Sp01PropStage missing");
            int undoBefore = (int)Get(stageT, stage, "PropUndoDepth");
            Vector3 heldAtDrop = prop.transform.position;
            string drop = Route("ACT_V5_PROP_DROP");
            Assert.AreEqual("已松手", drop, "ACT_V5_PROP_DROP 失败: " + drop);
            Assert.AreEqual("PhysicsFalling", Get(interactT, interact, "State").ToString(), "松手后应进入 PhysicsFalling");
            var hull = (BoxCollider)Get(interactT, interact, "hull");
            var body = (Rigidbody)Get(interactT, interact, "body");
            Assert.IsNotNull(hull, "道具缺少 hull Collider");
            Assert.IsNotNull(body, "道具缺少 Rigidbody");
            Assert.IsFalse(hull.isTrigger, "掉落时 hull.isTrigger 必须为 false");
            Assert.IsTrue(body.useGravity, "掉落时 useGravity 必须为 true");
            Assert.IsFalse(body.isKinematic, "掉落时 isKinematic 必须为 false");
            yield return WaitUntil(() => Get(interactT, interact, "State").ToString() == "GroundedStatic", 8f,
                "道具自由下落停稳");
            yield return WaitFrames(2);
            var stageTf = (Transform)Get(T("Sp01EntityRegistry"), null, "Stage");
            var floor = stageTf != null ? stageTf.Find("V5PropFloor") : null;
            Assert.IsNotNull(floor, "下落兜底 V5PropFloor 未创建");
            Assert.IsTrue(body.isKinematic && !body.useGravity, "停稳后 Rigidbody 应冻结");
            Assert.IsFalse(hull.isTrigger, "停稳后 hull 仍不得为 trigger");
            Vector3 settled = prop.transform.position;
            Assert.IsFalse(float.IsNaN(settled.x) || float.IsNaN(settled.y) || float.IsNaN(settled.z), "掉落停稳坐标出现 NaN");
            Assert.Greater(Vector3.Distance(heldAtDrop, settled), 0.002f, "道具未真正下落移动");
            int undoAfter = (int)Get(stageT, stage, "PropUndoDepth");
            Assert.AreEqual(undoBefore + 1, undoAfter, "掉落停稳后应生成一条 PropMoveRecord");
            Debug.Log("[V5STEP6] drop settled " + settled.ToString("F3") + " undo=" + undoBefore + "->" + undoAfter);

            // 4) 撤销：回到拿取前位置，残差 < 0.001
            string undo = Route("ACT_V5_PROP_UNDO");
            yield return WaitFrames(2);
            Assert.IsTrue(undo.Contains("已撤回") || undo.Contains("已还原"), "ACT_V5_PROP_UNDO 失败: " + undo);
            float posResidual = Vector3.Distance(prop.transform.position, beforePos);
            float rotResidual = Quaternion.Angle(prop.transform.rotation, beforeRot);
            Assert.Less(posResidual, 0.001f, "撤销后位置残差超限: " + posResidual.ToString("F5"));
            Assert.Less(rotResidual, 0.5f, "撤销后朝向残差超限: " + rotResidual.ToString("F3"));
            Assert.AreEqual("GroundedStatic", Get(interactT, interact, "State").ToString(), "撤销后应回到 GroundedStatic");
            Assert.AreEqual(undoBefore, (int)Get(stageT, stage, "PropUndoDepth"), "撤销后道具栈未消费");
            Debug.Log("[V5STEP6] undo residual pos=" + posResidual.ToString("F6") + " rot=" + rotResidual.ToString("F4"));

            // 5) 握力拿取：无手柄 grip=0 时按设计触发 Drop
            string grip = Route("ACT_V5_PROP_GRIP");
            Assert.AreEqual("已持物", grip, "ACT_V5_PROP_GRIP 失败: " + grip);
            int guard = 0;
            while (Get(interactT, interact, "State").ToString() == "HeldByActor" && guard++ < 6) yield return null;
            Assert.AreNotEqual("HeldByActor", Get(interactT, interact, "State").ToString(),
                "无手柄 grip=0 时未按设计触发 Drop（疑有虚拟手柄握力）");
            yield return WaitUntil(() => Get(interactT, interact, "State").ToString() == "GroundedStatic", 8f,
                "握力失效掉落后停稳");
            Assert.AreEqual(undoBefore + 1, (int)Get(stageT, stage, "PropUndoDepth"), "握力掉落后应再次写入 PropMoveRecord");
            string undo2 = Route("ACT_V5_PROP_UNDO");
            yield return WaitFrames(2);
            Assert.IsTrue(undo2.Contains("已撤回") || undo2.Contains("已还原"), "第二次撤销失败: " + undo2);
            Assert.Less(Vector3.Distance(prop.transform.position, beforePos), 0.001f, "第二次撤销位置残差超限");
            yield return Capture(_stamp + "_Editor_片场动作工具面板.png");
        }

        // ===== ② 自由换人：带骨骼 + 无骨骼 GLB，ID / 走位 / 相机绑定不断链 =====
        [UnityTest]
        public IEnumerator Step6_02_CharacterSwap_RiggedAndUnriggedGlb_KeepsIdentityRouteAndCamera()
        {
            LogAssert.ignoreFailingMessages = true;
            yield return EnterIdeaProject();
            var shellT = T("V5StudioShellBridge");
            var shell = UnityEngine.Object.FindAnyObjectByType(shellT);
            var motionT = T("V5ActorMotionEditorPanel");
            var motion = Get(shellT, shell, "Motion");
            var swapperT = T("V5CharacterSwapper");
            var itemT = T("Sp01WorldItem");
            var entityT = T("Sp01EntityRegistry");
            var rigT = T("Sp01ShotRig");
            var rig = UnityEngine.Object.FindAnyObjectByType(rigT);
            Assert.IsNotNull(rig, "Sp01ShotRig missing");

            var actors = FindUserItems("user.actor.");
            Assert.GreaterOrEqual(actors.Count, 1, "种子演员缺失");
            var actorItem = actors[0];
            string actorId = PieceIdOf(actorItem);
            Transform actorTf = actorItem.transform;
            Vector3 actorPos = actorTf.position;

            yield return SelectPiece(actorItem);
            // 走位入口：选中演员后记起点/终点
            var castPathT = T("Sp01CastPath");
            var castPath = Call(castPathT, null, "Ensure");
            Assert.IsNotNull(castPath, "Sp01CastPath 未就绪");
            string fromNote = (string)Call(castPathT, castPath, "SetEnd", false);
            Assert.IsTrue(fromNote.Contains("起点已设"), "带骨演员起点设置失败: " + fromNote);
            string toNote = (string)Call(castPathT, castPath, "SetEnd", true);
            Assert.IsTrue(toNote.Contains("终点已设"), "带骨演员终点设置失败: " + toNote);
            yield return WaitFrames(2);

            string opened = Route("ACT_V5_ACT_EDIT");
            yield return WaitFrames(2);
            Assert.IsTrue((bool)Get(motionT, motion, "IsOpen"), "片场工具面板未打开: " + opened);
            Assert.AreEqual(actorId, GetString(Get(motionT, motion, "actor"), swapperT, "Id"), "面板当前演员不是所选演员");

            // A) 带骨骼版本（内置演员切换）
            string riggedRes = Route("ACT_V5_SWAP_BUILTIN");
            float deadline = Time.realtimeSinceStartup + 6f;
            var swapper = actorItem.GetComponent(swapperT);
            while (swapper != null && !(GetString(swapper, swapperT, "Status") ?? "").Contains("换人完成")
                   && Time.realtimeSinceStartup < deadline) yield return null;
            yield return WaitFrames(3);
            Assert.IsNotNull(swapper, "换人后缺少 V5CharacterSwapper");
            Assert.IsTrue((GetString(swapper, swapperT, "Status") ?? "").Contains("换人完成"), "带骨换人未完成: " + riggedRes + " / " + GetString(swapper, swapperT, "Status"));
            Assert.AreEqual(actorId, PieceIdOf(actorItem), "带骨换人后演员 pieceId 被改写");
            Assert.AreEqual(actorId, GetString(swapper, swapperT, "Id"), "带骨换人后 Swapper.Id 变化");
            var rigComp = (Animator)Get(swapperT, swapper, "Rig");
            Assert.IsNotNull(rigComp, "带骨版本必须有 Animator");
            Assert.IsNotNull((Transform)Get(swapperT, swapper, "Head"), "带骨演员 Head 挂点缺失");
            Assert.IsNotNull((Transform)Get(swapperT, swapper, "Left"), "带骨演员 Left 挂点缺失");
            Assert.IsNotNull((Transform)Get(swapperT, swapper, "Right"), "带骨演员 Right 挂点缺失");
            bool human = rigComp.avatar != null && rigComp.avatar.isValid && rigComp.isHuman;
            if (human)
            {
                var ik = rigComp.GetComponent(T("HumanoidThreePointIkDriver"));
                Assert.IsNotNull(ik, "Humanoid 带骨演员必须自动挂 HumanoidThreePointIkDriver");
            }
            else
            {
                Transform socks = actorTf.Find("Root");
                Assert.IsNotNull(socks, "非 Humanoid 带骨演员应生成虚拟 Root 挂点");
                Assert.IsNotNull(socks.Find("Head"), "非 Humanoid 带骨演员缺少虚拟 Head");
                Assert.IsNotNull(socks.Find("Hand_L"), "非 Humanoid 带骨演员缺少虚拟 Hand_L");
                Assert.IsNotNull(socks.Find("Hand_R"), "非 Humanoid 带骨演员缺少虚拟 Hand_R");
            }
            Assert.AreEqual(actorId, GetString(swapper, swapperT, "Id"), "带骨换人后 Id 断裂");
            Assert.IsTrue((bool)Get(itemT, actorItem, "Actor"), "带骨换人后不再被识别为演员");
            object desc1 = Get(swapperT, swapper, "Current");
            Assert.IsNotNull(desc1, "带骨换人后 Current 描述为空");
            string descId1 = GetString(desc1, desc1.GetType(), "entityId");
            Assert.AreEqual(actorId, descId1, "带骨换人后描述 entityId 不一致");
            var camIds1 = Get(desc1.GetType(), desc1, "cameraIds") as string[];
            Assert.IsNotNull(camIds1, "带骨换人后 cameraIds 为空");
            Assert.GreaterOrEqual(camIds1.Length, 1, "带骨换人后未保留相机绑定");
            var rigLook = (Transform)Get(rigT, rig, "lookTarget");
            Assert.AreEqual(actorTf, rigLook, "带骨换人后相机锁定主体被改断链");
            Assert.Less(Vector3.Distance(actorPos, actorTf.position), 0.05f, "换人不应移动演员根节点");
            var resolved = Call(entityT, null, "Resolve", actorId);
            Assert.IsNotNull(resolved, "换人后实体注册表解析不到原 Id");
            Assert.AreEqual(actorTf, Get(resolved.GetType(), resolved, "Anchor") as Transform, "换人后实体 Anchor 改指他处");
            string from1 = Route("ACT_V5_ACT_FROM");
            string to1 = Route("ACT_V5_ACT_TO");
            yield return WaitFrames(2);
            Assert.AreEqual("已设起点", from1, "带骨换人后走位起点设置失败: " + from1);
            Assert.AreEqual("已设终点", to1, "带骨换人后走位终点设置失败: " + to1);
            var perfComp = UnityEngine.Object.FindAnyObjectByType(T("Sp01Performance"));
            Assert.IsNotNull(perfComp, "Sp01Performance missing");
            Assert.AreEqual(actorTf, (Transform)Get(T("Sp01Performance"), perfComp, "lead"), "换人后走位主角未保持");
            Assert.AreEqual(actorTf, (Transform)Get(rigT, rig, "lookTarget"), "换人后走位/相机锁定主体断链");
            string castFile = Path.Combine(ShotField.Core.SceneEditStateStore.ResolveFolder(), "cast_routes.json");
            Assert.IsTrue(File.Exists(castFile) && File.ReadAllText(castFile).Contains(actorId), "走位存档缺少换人后的演员 Id: " + castFile);
            Debug.Log("[V5STEP6] rigged swap ok human=" + human + " status=" + GetString(swapper, swapperT, "Status") + " cams=" + string.Join(",", camIds1));

            // B) 无骨骼 GLB（真实存在的非绑定 GLB）
            string glb = Path.GetFullPath(Path.Combine(Application.dataPath, "Models", "LocalGenerated", "generated_prop_v01.glb"));
            Assert.IsTrue(File.Exists(glb), "测试用 GLB 不存在: " + glb);
            GUIUtility.systemCopyBuffer = glb;
            string swapGlb = Route("ACT_V5_SWAP_CHAR");
            deadline = Time.realtimeSinceStartup + 25f;
            while (!(GetString(swapper, swapperT, "Status") ?? "").Contains("换人完成") && Time.realtimeSinceStartup < deadline) yield return null;
            yield return WaitFrames(4);
            string statusGlb = GetString(swapper, swapperT, "Status") ?? "";
            Assert.IsTrue(statusGlb.Contains("换人完成"), "无骨 GLB 换人未完成: " + swapGlb + " / " + statusGlb);
            Assert.IsTrue(statusGlb.Contains("虚拟挂点"), "无骨 GLB 应生成虚拟挂点: " + statusGlb);
            Assert.IsNull((Animator)Get(swapperT, swapper, "Rig"), "无骨 GLB 不应有 Animator");
            Transform rootSockets = actorTf.Find("Root");
            Assert.IsNotNull(rootSockets, "无骨 GLB 缺少虚拟 Root");
            var headSock = rootSockets.Find("Head");
            var leftSock = rootSockets.Find("Hand_L");
            var rightSock = rootSockets.Find("Hand_R");
            Assert.IsNotNull(headSock, "无骨 GLB 缺少虚拟 Head");
            Assert.IsNotNull(leftSock, "无骨 GLB 缺少虚拟 Hand_L");
            Assert.IsNotNull(rightSock, "无骨 GLB 缺少虚拟 Hand_R");
            Assert.AreSame(headSock, (Transform)Get(swapperT, swapper, "Head"), "Swapper.Head 未指向虚拟 Head");
            Assert.AreSame(leftSock, (Transform)Get(swapperT, swapper, "Left"), "Swapper.Left 未指向虚拟 Hand_L");
            Assert.AreSame(rightSock, (Transform)Get(swapperT, swapper, "Right"), "Swapper.Right 未指向虚拟 Hand_R");
            Assert.IsFalse(float.IsNaN(headSock.position.y) || Mathf.Abs(headSock.lossyScale.y) < 1e-6f, "虚拟 Head 位置/缩放异常");
            Assert.AreEqual(actorId, PieceIdOf(actorItem), "无骨换人后演员 pieceId 被改写");
            Assert.AreEqual(actorId, GetString(swapper, swapperT, "Id"), "无骨换人后 Swapper.Id 变化");
            Assert.IsTrue((bool)Get(itemT, actorItem, "Actor"), "无骨换人后不再被识别为演员");
            Assert.Less(Vector3.Distance(actorPos, actorTf.position), 0.05f, "无骨换人不应移动演员根节点");
            object desc2 = Get(swapperT, swapper, "Current");
            Assert.IsNotNull(desc2, "无骨换人后 Current 描述为空");
            Assert.AreEqual(actorId, GetString(desc2, desc2.GetType(), "entityId"), "无骨换人后描述 entityId 不一致");
            Assert.AreEqual(glb, GetString(desc2, desc2.GetType(), "modelRef"), "无骨换人后描述 modelRef 不是所选 GLB");
            var camIds2 = Get(desc2.GetType(), desc2, "cameraIds") as string[];
            Assert.IsNotNull(camIds2, "无骨换人后 cameraIds 为空");
            Assert.GreaterOrEqual(camIds2.Length, 1, "无骨换人后未保留相机绑定");
            Assert.AreEqual(actorTf, (Transform)Get(rigT, rig, "lookTarget"), "无骨换人后相机锁定主体断链");
            var resolved2 = Call(entityT, null, "Resolve", actorId);
            Assert.IsNotNull(resolved2, "无骨换人后实体注册表解析不到原 Id");
            Assert.AreEqual(actorTf, Get(resolved2.GetType(), resolved2, "Anchor") as Transform, "无骨换人后实体 Anchor 改指他处");
            string from2 = Route("ACT_V5_ACT_FROM");
            string to2 = Route("ACT_V5_ACT_TO");
            yield return WaitFrames(2);
            Assert.AreEqual("已设起点", from2, "无骨换人后走位起点设置失败: " + from2);
            Assert.AreEqual("已设终点", to2, "无骨换人后走位终点设置失败: " + to2);
            Assert.AreEqual(actorTf, (Transform)Get(rigT, rig, "lookTarget"), "无骨换人后走位/相机锁定主体断链");
            Assert.IsTrue(File.ReadAllText(castFile).Contains(actorId), "无骨换人后走位存档丢失演员 Id");
            yield return Capture(_stamp + "_Editor_换人后片场.png");
            Debug.Log("[V5STEP6] unrigged swap ok glb=" + glb + " status=" + statusGlb + " cams=" + string.Join(",", camIds2));
        }

        // ===== ③ 30Hz 录制 → 锁定搭戏 → 裁剪/倍速/去抖/原稿 → .anim 导出 =====
        [UnityTest]
        public IEnumerator Step6_03_Motion30Hz_RecordLockPartners_TrimRateSmoothReset_AndAnimExport()
        {
            LogAssert.ignoreFailingMessages = true;
            yield return EnterIdeaProject();
            var shellT = T("V5StudioShellBridge");
            var shell = UnityEngine.Object.FindAnyObjectByType(shellT);
            var motionT = T("V5ActorMotionEditorPanel");
            var motion = Get(shellT, shell, "Motion");
            var recT = T("V5ActorPerformanceRecorder");
            var swapperT = T("V5CharacterSwapper");
            var exT = T("Sp01ExportBridge");
            var ex = UnityEngine.Object.FindAnyObjectByType(exT);
            Assert.IsNotNull(ex, "Sp01ExportBridge missing");

            var actors = FindUserItems("user.actor.");
            Assert.GreaterOrEqual(actors.Count, 2, "需要两位演员用于分轨录制");
            var actorA = actors[0];
            var actorB = actors[1];
            string idA = PieceIdOf(actorA);
            string idB = PieceIdOf(actorB);
            Debug.Log("[V5STEP6] actors A=" + idA + " B=" + idB);

            yield return SelectPiece(actorA);
            string opened = Route("ACT_V5_ACT_EDIT");
            yield return WaitFrames(2);
            Assert.IsTrue((bool)Get(motionT, motion, "IsOpen"), "片场工具面板未打开: " + opened);
            Assert.AreEqual(idA, GetString(Get(motionT, motion, "actor"), swapperT, "Id"), "面板演员不是 A");

            // A 换成无骨 GLB，让头部与左右手都随视角变化，验证真实头手采样
            string glb = Path.GetFullPath(Path.Combine(Application.dataPath, "Models", "LocalGenerated", "generated_prop_v01.glb"));
            Assert.IsTrue(File.Exists(glb), "测试用 GLB 不存在: " + glb);
            GUIUtility.systemCopyBuffer = glb;
            string swap = Route("ACT_V5_SWAP_CHAR");
            var swapperA = actorA.GetComponent(swapperT);
            Assert.IsNotNull(swapperA, "演员 A 缺少 V5CharacterSwapper");
            float deadline = Time.realtimeSinceStartup + 25f;
            while (!(GetString(swapperA, swapperT, "Status") ?? "").Contains("换人完成") && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.IsTrue((GetString(swapperA, swapperT, "Status") ?? "").Contains("换人完成"), "A 换无骨 GLB 失败: " + swap + " / " + GetString(swapperA, swapperT, "Status"));
            Assert.AreEqual(idA, GetString(Get(motionT, motion, "actor"), swapperT, "Id"), "换装后面板演员不是 A");

            var recorder = UnityEngine.Object.FindAnyObjectByType(recT);
            Assert.IsNotNull(recorder, "V5ActorPerformanceRecorder missing");
            var cam = Camera.main;
            Assert.IsNotNull(cam, "Camera.main missing");
            Quaternion camRot0 = cam.transform.rotation;

            // 1) 录制 A：旋转相机 1.5s，制造头手采样变化
            string recA = Route("ACT_V5_ACT_REC");
            Assert.IsTrue(recA.Contains("正在录表演"), "开始录 A 失败: " + recA);
            Assert.IsTrue((bool)Get(recT, recorder, "Recording"), "录制状态未置位");
            float t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < 1.5f)
            {
                float e = Time.realtimeSinceStartup - t0;
                cam.transform.rotation = camRot0 * Quaternion.Euler(24f * Mathf.Sin(e * 2.9f), 74f * e, 16f * Mathf.Sin(e * 1.9f));
                yield return null;
            }
            string stopA = Route("ACT_V5_ACT_REC");
            yield return null;
            cam.transform.rotation = camRot0;
            yield return WaitFrames(2);
            Assert.IsTrue(stopA.Contains("已存"), "停止录 A 未保存: " + stopA);
            var takeA = (ActorTake)Call(recT, recorder, "Take", idA);
            Assert.IsNotNull(takeA, "A 的表演轨道未落盘");
            Assert.IsNotNull(takeA.performanceFrames, "A 缺少 performanceFrames");
            Assert.GreaterOrEqual(takeA.performanceFrames.Count, 32, "A 1.5s 录制帧数不足 30Hz: " + takeA.performanceFrames.Count);
            float dt = takeA.performanceFrames[1].time - takeA.performanceFrames[0].time;
            Assert.AreEqual(1f / 30f, dt, 0.004f, "A 采样间隔不是 30Hz: " + dt.ToString("F5"));
            Assert.AreEqual(0f, takeA.performanceFrames[0].time, 0.001f, "A 首帧时间未归零");
            for (int i = 1; i < takeA.performanceFrames.Count; i++)
                Assert.Greater(takeA.performanceFrames[i].time, takeA.performanceFrames[i - 1].time, "A 时间戳未严格递增 @" + i);
            var fA0 = takeA.performanceFrames[0];
            var fAl = takeA.performanceFrames[takeA.performanceFrames.Count - 1];
            float headAngle = Quaternion.Angle(fA0.headRotation, fAl.headRotation);
            float leftMove = Vector3.Distance(fA0.leftHandPosition, fAl.leftHandPosition);
            float rightMove = Vector3.Distance(fA0.rightHandPosition, fAl.rightHandPosition);
            Assert.Greater(headAngle, 8f, "A 头部旋转采样无明显变化: " + headAngle.ToString("F2"));
            Assert.Greater(leftMove, 0.004f, "A 左手位置采样无明显变化: " + leftMove.ToString("F4"));
            Assert.Greater(rightMove, 0.004f, "A 右手位置采样无明显变化: " + rightMove.ToString("F4"));
            foreach (var f in takeA.performanceFrames)
            {
                Assert.IsTrue(IsFinite(f.headPosition) && IsFinite(f.leftHandPosition) && IsFinite(f.rightHandPosition), "A 采样出现 NaN/Inf");
            }
            string takeIdA = takeA.takeId;
            int countA = takeA.performanceFrames.Count;
            Debug.Log("[V5STEP6] record A frames=" + countA + " dur=" + takeA.duration.ToString("F2") + " headAngle=" + headAngle.ToString("F1") + " handMove=" + leftMove.ToString("F4") + "/" + rightMove.ToString("F4"));

            // 2) 锁定 A
            string lockA = Route("ACT_V5_ACT_LOCK");
            yield return WaitFrames(1);
            Assert.IsTrue(lockA.Contains("已锁定"), "锁定 A 失败: " + lockA);
            Assert.IsTrue((bool)Call(recT, recorder, "IsLocked", idA), "A 锁定状态未生效");
            Assert.AreEqual(idA, GetString(Get(motionT, motion, "actor"), swapperT, "Id"), "锁定不应切换当前演员");

            // 3) 切到 B 搭戏录制：A 同步回放且不被覆盖
            for (int i = 0; i < Mathf.Max(actors.Count, 2); i++)
            {
                string cur = GetString(Get(motionT, motion, "actor"), swapperT, "Id");
                if (cur == idB) break;
                Route("ACT_V5_ACT_NEXT");
                yield return null;
            }
            Assert.AreEqual(idB, GetString(Get(motionT, motion, "actor"), swapperT, "Id"), "未切到演员 B");
            var swapperA2 = actorA.GetComponent(swapperT);
            Quaternion aHomeHead = ((Transform)Get(swapperT, swapperA2, "Head")).rotation;
            string recB = Route("ACT_V5_ACT_REC");
            Assert.IsTrue(recB.Contains("正在录表演"), "开始录 B 失败: " + recB);
            float maxPartnerAngle = 0f;
            t0 = Time.realtimeSinceStartup;
            int frame = 0;
            while (Time.realtimeSinceStartup - t0 < 1.1f)
            {
                float sign = (frame++ % 2 == 0) ? 1f : -1f;
                cam.transform.rotation = camRot0 * Quaternion.Euler(30f * sign, 46f * sign, 0f);
                float ang = Quaternion.Angle(aHomeHead, ((Transform)Get(swapperT, swapperA2, "Head")).rotation);
                if (ang > maxPartnerAngle) maxPartnerAngle = ang;
                yield return null;
            }
            string stopB = Route("ACT_V5_ACT_REC");
            yield return null;
            cam.transform.rotation = camRot0;
            yield return WaitFrames(2);
            Assert.IsTrue(stopB.Contains("已存"), "停止录 B 未保存: " + stopB);
            Assert.Greater(maxPartnerAngle, 6f, "B 录制期间 A 未按锁定轨同步回放: maxAngle=" + maxPartnerAngle.ToString("F2"));
            var takeB = (ActorTake)Call(recT, recorder, "Take", idB);
            Assert.IsNotNull(takeB, "B 的表演轨道未落盘");
            Assert.GreaterOrEqual(takeB.performanceFrames.Count, 20, "B 录制帧数不足: " + takeB.performanceFrames.Count);
            var takeA2 = (ActorTake)Call(recT, recorder, "Take", idA);
            Assert.IsNotNull(takeA2, "B 录制后 A 轨道消失");
            Assert.AreEqual(takeIdA, takeA2.takeId, "B 录制覆盖了 A 的轨道");
            Assert.AreEqual(countA, takeA2.performanceFrames.Count, "B 录制后 A 帧数变化");
            Assert.IsTrue((bool)Call(recT, recorder, "IsLocked", idA), "B 录制后 A 锁定丢失");
            Assert.IsFalse((bool)Call(recT, recorder, "IsLocked", idB), "B 不应被锁定");
            string saveDir = (string)Get(T("Sp01Root"), null, "SaveDirOverride");
            string tracksFile = Path.Combine(Path.Combine(saveDir, "ActorMotions"), "tracks.json");
            Assert.IsTrue(File.Exists(tracksFile), "ActorMotions/tracks.json 未落盘: " + tracksFile);
            string tracksText = File.ReadAllText(tracksFile);
            Assert.IsTrue(tracksText.Contains(takeIdA) && tracksText.Contains(takeB.takeId), "tracks.json 未同时记录 A/B 轨道");
            Debug.Log("[V5STEP6] record B frames=" + takeB.performanceFrames.Count + " A-partner maxAngle=" + maxPartnerAngle.ToString("F1") + " takeA=" + takeIdA + " takeB=" + takeB.takeId);

            // 4) 对未锁定角色 B：裁剪 / 变速 / 去抖 / 原稿
            var origB = new List<PerformancePoseFrame>(takeB.performanceFrames);
            int count0 = origB.Count;
            float dur0 = takeB.duration;
            float speed0 = (float)Call(recT, recorder, "Speed", idB);
            Assert.AreEqual(1f, speed0, 0.001f, "初始倍速应为 1");

            string trimIn = Route("ACT_V5_ACT_IN");
            yield return null;
            Assert.IsTrue(trimIn.Contains("已存"), "剪开头失败: " + trimIn);
            var afterIn = (ActorTake)Call(recT, recorder, "Take", idB);
            Assert.AreEqual(count0 - 3, afterIn.performanceFrames.Count, "ACT_IN 应裁掉 0.1s≈3 帧");
            Assert.AreEqual(0f, afterIn.performanceFrames[0].time, 0.001f, "ACT_IN 后首帧时间未归零");
            Assert.AreEqual(dur0 - 0.1f, afterIn.duration, 0.015f, "ACT_IN 后时长应减少 0.1s");

            int beforeOut = afterIn.performanceFrames.Count;
            float durBeforeOut = afterIn.duration;
            string trimOut = Route("ACT_V5_ACT_OUT");
            yield return null;
            Assert.IsTrue(trimOut.Contains("已存"), "剪结尾失败: " + trimOut);
            var afterOut = (ActorTake)Call(recT, recorder, "Take", idB);
            Assert.AreEqual(beforeOut - 3, afterOut.performanceFrames.Count, "ACT_OUT 应裁掉 0.1s≈3 帧");
            Assert.AreEqual(durBeforeOut - 0.1f, afterOut.duration, 0.015f, "ACT_OUT 后时长应减少 0.1s");

            float[] speeds = { 0.5f, 0.75f, 1f, 1.25f, 1.5f, 2f };
            for (int i = 0; i < speeds.Length; i++)
            {
                var pre = (ActorTake)Call(recT, recorder, "Take", idB);
                float preSpeed = (float)Call(recT, recorder, "Speed", idB);
                float preDur = pre.duration;
                int preCount = pre.performanceFrames.Count;
                string rateRes = Route("ACT_V5_ACT_RATE" + i);
                yield return null;
                Assert.IsTrue(rateRes.Contains("已存"), "ACT_RATE" + i + " 失败: " + rateRes);
                var post = (ActorTake)Call(recT, recorder, "Take", idB);
                float postSpeed = (float)Call(recT, recorder, "Speed", idB);
                Assert.AreEqual(speeds[i], postSpeed, 0.001f, "ACT_RATE" + i + " 倍速不匹配");
                Assert.AreEqual(preCount, post.performanceFrames.Count, "ACT_RATE" + i + " 不应改变帧数");
                Assert.AreEqual(preDur * preSpeed / speeds[i], post.duration, 0.03f, "ACT_RATE" + i + " 时长缩放不正确");
                Assert.AreEqual(0f, post.performanceFrames[0].time, 0.001f, "ACT_RATE" + i + " 首帧时间未归零");
            }
            Route("ACT_V5_ACT_RATE2"); // 回到 1×
            yield return null;
            Assert.AreEqual(1f, (float)Call(recT, recorder, "Speed", idB), 0.001f, "回 1× 失败");

            var beforeSmooth = (ActorTake)Call(recT, recorder, "Take", idB);
            var smoothFramesBefore = new List<PerformancePoseFrame>(beforeSmooth.performanceFrames);
            float durBeforeSmooth = beforeSmooth.duration;
            string smoothRes = Route("ACT_V5_ACT_SMOOTH");
            yield return null;
            Assert.IsTrue(smoothRes.Contains("已存"), "ACT_SMOOTH 失败: " + smoothRes);
            var afterSmooth = (ActorTake)Call(recT, recorder, "Take", idB);
            Assert.AreEqual(smoothFramesBefore.Count, afterSmooth.performanceFrames.Count, "ACT_SMOOTH 不应改变帧数");
            Assert.AreEqual(durBeforeSmooth, afterSmooth.duration, 0.005f, "ACT_SMOOTH 不应改变时长");
            Assert.AreEqual(1f, (float)Call(recT, recorder, "Speed", idB), 0.001f, "ACT_SMOOTH 不应改变倍速");
            float smoothDelta = 0f;
            for (int i = 1; i < smoothFramesBefore.Count - 1; i++)
            {
                float d = Quaternion.Angle(smoothFramesBefore[i].headRotation, afterSmooth.performanceFrames[i].headRotation);
                if (d > smoothDelta) smoothDelta = d;
                Assert.Less(Vector3.Distance(smoothFramesBefore[i].rootPosition, afterSmooth.performanceFrames[i].rootPosition), 0.0001f, "去抖不应改变根位移");
            }
            Assert.Greater(smoothDelta, 0.5f, "ACT_SMOOTH 未对邻域头手帧产生平滑变化: delta=" + smoothDelta.ToString("F3"));
            Assert.Less(Quaternion.Angle(smoothFramesBefore[0].headRotation, afterSmooth.performanceFrames[0].headRotation), 0.01f, "ACT_SMOOTH 不应改动首帧");
            Assert.Less(Quaternion.Angle(smoothFramesBefore[smoothFramesBefore.Count - 1].headRotation,
                afterSmooth.performanceFrames[afterSmooth.performanceFrames.Count - 1].headRotation), 0.01f, "ACT_SMOOTH 不应改动末帧");

            string resetRes = Route("ACT_V5_ACT_RESET");
            yield return null;
            Assert.IsTrue(resetRes.Contains("已存"), "ACT_RESET 失败: " + resetRes);
            var afterReset = (ActorTake)Call(recT, recorder, "Take", idB);
            Assert.AreEqual(count0, afterReset.performanceFrames.Count, "原稿帧数未还原");
            Assert.AreEqual(dur0, afterReset.duration, 0.02f, "原稿时长未还原");
            Assert.AreEqual(1f, (float)Call(recT, recorder, "Speed", idB), 0.001f, "原稿倍速未还原为 1");
            Assert.Less(Quaternion.Angle(origB[0].headRotation, afterReset.performanceFrames[0].headRotation), 0.05f, "原稿首帧数据不一致");
            Assert.Less(Quaternion.Angle(origB[origB.Count - 1].headRotation, afterReset.performanceFrames[afterReset.performanceFrames.Count - 1].headRotation), 0.05f, "原稿末帧数据不一致");
            Debug.Log("[V5STEP6] edit ok in/out, rates 0..5, smoothDelta=" + smoothDelta.ToString("F3") + " reset count=" + afterReset.performanceFrames.Count);

            // 5) .anim 导出与回读
            string animRes = Route("ACT_V5_ACT_ANIM");
            yield return null;
            Assert.AreEqual("动作已导出", animRes, "ACT_V5_ACT_ANIM 失败: " + animRes);
            string exportRoot = GetString(ex, exT, "ExportRoot");
            string animPath = Path.Combine(exportRoot, afterReset.takeId + ".anim");
            Assert.IsTrue(File.Exists(animPath), ".anim 未落盘: " + animPath);
            string animText = File.ReadAllText(animPath);
            Assert.IsTrue(animText.Contains("AnimationClip:") && animText.Contains("m_Name: " + afterReset.takeId), ".anim 头部结构异常");
            Assert.IsTrue(animText.Contains("m_LocalPosition.x") && animText.Contains("localEulerAnglesRaw.y"), ".anim 缺少根位移/旋转曲线");
            Assert.IsTrue(animText.Contains("path: Root/Head") && animText.Contains("path: Root/Hand_L") && animText.Contains("path: Root/Hand_R"), ".anim 缺少头手曲线路径");
            Assert.IsFalse(Regex.IsMatch(animText, @"\b(NaN|Infinity)\b"), ".anim 含 NaN/Infinity");
            int curveKeys = Regex.Matches(animText, @"value: \{" ).Count + Regex.Matches(animText, @"\n\s+value: -?[0-9]").Count;
            Assert.Greater(curveKeys, 30, ".anim 曲线关键帧过少: " + curveKeys);
            Debug.Log("[V5STEP6] anim=" + animPath + " bytes=" + new FileInfo(animPath).Length + " keys=" + curveKeys);

            var panelRoot = (Transform)Get(motionT, motion, "root");
            Assert.IsNotNull(panelRoot, "V5Production 面板根缺失");
            Assert.IsTrue(panelRoot.gameObject.activeInHierarchy, "V5Production 面板未激活");
            AuditPanelLayout(panelRoot, "V5Production", .25f, .22f);
            yield return Capture(_stamp + "_Editor_动作编辑面板.png");
            Route("ACT_V5_ACT_CLOSE");
            yield return WaitFrames(2);
        }

        static bool IsFinite(Vector3 v) => !float.IsNaN(v.x) && !float.IsNaN(v.y) && !float.IsNaN(v.z)
            && !float.IsInfinity(v.x) && !float.IsInfinity(v.y) && !float.IsInfinity(v.z);

        // ===== ④ 全画幅（预设 + 自定义奇偶）与混合制片交接包 =====
        [UnityTest]
        public IEnumerator Step6_04_AspectPresetsCustomParity_MonitorSafeFrame_AndHybridDeliver()
        {
            LogAssert.ignoreFailingMessages = true;
            yield return EnterIdeaProject();
            var shellT = T("V5StudioShellBridge");
            var shell = UnityEngine.Object.FindAnyObjectByType(shellT);
            var motionT = T("V5ActorMotionEditorPanel");
            var motion = Get(shellT, shell, "Motion");
            var prodT = T("V5ProductionAspectAndDeliver");
            var exT = T("Sp01ExportBridge");
            var ex = UnityEngine.Object.FindAnyObjectByType(exT);
            Assert.IsNotNull(ex, "Sp01ExportBridge missing");
            var rigT = T("Sp01ShotRig");
            var rig = UnityEngine.Object.FindAnyObjectByType(rigT);
            Assert.IsNotNull(rig, "Sp01ShotRig missing");
            var rootT = T("Sp01Root");
            var root = Get(rootT, null, "Instance");
            Assert.IsNotNull(root, "Sp01Root missing");

            string opened = Route("ACT_V5_ACT_EDIT");
            yield return WaitFrames(2);
            Assert.IsTrue((bool)Get(motionT, motion, "IsOpen"), "片场工具面板未打开: " + opened);

            var camA = (Camera)Get(rigT, rig, "cameraA");
            var camB = (Camera)Get(rigT, rig, "cameraB");
            Assert.IsNotNull(camA, "cameraA missing");
            Assert.IsNotNull(camB, "cameraB missing");
            Camera FilmCam() => (Camera)Get(exT, ex, "FilmCamera");

            void AssertAspect(string label, int w, int h)
            {
                Assert.AreEqual(w, (int)Get(prodT, null, "Width"), label + " Width");
                Assert.AreEqual(h, (int)Get(prodT, null, "Height"), label + " Height");
                float aspect = w / (float)h;
                Assert.AreEqual(aspect, (float)Get(prodT, null, "Aspect"), 0.0005f, label + " Aspect 属性");
                Assert.AreEqual((float)w / h, FilmCam().aspect, 0.0005f, label + " FilmCamera.aspect");
                Assert.AreEqual((float)w / h, camA.aspect, 0.0005f, label + " cameraA.aspect");
                Assert.AreEqual((float)w / h, camB.aspect, 0.0005f, label + " cameraB.aspect");
                Assert.AreEqual(w, (int)Get(exT, ex, "clayWidth"), label + " clayWidth");
                Assert.AreEqual(h, (int)Get(exT, ex, "clayHeight"), label + " clayHeight");
                object rec = Get(exT, ex, "PrevisRecorder");
                Assert.IsNotNull(rec, label + " PrevisRecorder missing");
                Assert.AreEqual(w, (int)Get(rec.GetType(), rec, "width"), label + " VideoRecorderController.width");
                Assert.AreEqual(h, (int)Get(rec.GetType(), rec, "height"), label + " VideoRecorderController.height");
            }

            // 预设画幅：16:9 / 9:16 / 2.39:1 / 1:1
            Assert.AreEqual("画幅 1920 × 1080", Route("ACT_V5_ASPECT_WIDE"), "ACT_V5_ASPECT_WIDE");
            AssertAspect("16:9", 1920, 1080);
            Assert.AreEqual("画幅 1080 × 1920", Route("ACT_V5_ASPECT_TALL"), "ACT_V5_ASPECT_TALL");
            AssertAspect("9:16", 1080, 1920);
            Assert.AreEqual("画幅 2390 × 1000", Route("ACT_V5_ASPECT_FILM"), "ACT_V5_ASPECT_FILM");
            AssertAspect("2.39:1", 2390, 1000);
            Assert.AreEqual("画幅 1920 × 1920", Route("ACT_V5_ASPECT_SQUARE"), "ACT_V5_ASPECT_SQUARE");
            AssertAspect("1:1", 1920, 1920);
            Assert.AreEqual("画幅 1920 × 1440", Route("ACT_V5_ASPECT_TV"), "ACT_V5_ASPECT_TV");
            AssertAspect("4:3", 1920, 1440);

            // 自定义分辨率（偶/奇）+ 非法输入拒绝
            GUIUtility.systemCopyBuffer = "2048x858";
            Assert.AreEqual("画幅 2048 × 858", Route("ACT_V5_ASPECT_CUSTOM"), "自定义偶数分辨率");
            AssertAspect("custom-even", 2048, 858);
            byte[] evenFrame = (byte[])Call(exT, ex, "GrabClayFrame");
            Assert.IsNotNull(evenFrame, "偶数自定义画幅抓帧返回空");
            Assert.Greater(evenFrame.Length, 1000, "偶数自定义画幅抓帧失败");
            GUIUtility.systemCopyBuffer = "1279x719";
            string oddNote = Route("ACT_V5_ASPECT_CUSTOM");
            Debug.Log("[V5STEP6] odd custom result=" + oddNote);
            Assert.AreEqual("画幅 1279 × 719", oddNote, "自定义奇数分辨率");
            AssertAspect("custom-odd", 1279, 719);
            var oddBody = (byte[])Call(exT, ex, "GrabClayFrame");
            Assert.IsNotNull(oddBody, "奇数自定义画幅抓帧返回空");
            Assert.Greater(oddBody.Length, 1000, "奇数自定义画幅抓帧失败");
            GUIUtility.systemCopyBuffer = "0x1080";
            string badNote = Route("ACT_V5_ASPECT_CUSTOM");
            Assert.IsFalse(badNote.StartsWith("画幅"), "非法分辨率应被拒绝: " + badNote);
            AssertAspect("after-invalid", 1279, 719);

            // 导演监视器静帧 + 安全框：非 Review 显示、Review 隐藏
            var monitorGo = new GameObject("V6TestMonitor", typeof(RectTransform));
            var monitorRoot = (RectTransform)monitorGo.transform;
            var stillT = T("Sp01MonitorStill");
            var sessionT = T("Sp01Session");
            var modeT = T("Sp01WorkspaceHost").GetNestedType("Mode", BindingFlags.Public | BindingFlags.NonPublic);
            Assert.IsNotNull(modeT, "Missing nested type Sp01WorkspaceHost.Mode");
            SetField(sessionT, null, "Layout", Enum.Parse(modeT, "Scene"));
            bool stillOk = (bool)Call(stillT, null, "Apply", monitorRoot);
            Assert.IsTrue(stillOk, "Sp01MonitorStill.Apply 失败");
            var stillSlot = monitorRoot.Find("Still") as RectTransform;
            Assert.IsNotNull(stillSlot, "监视器 Still 槽缺失");
            for (int i = 0; i < 4; i++)
            {
                var edge = monitorRoot.Find("SafeEdge" + i);
                Assert.IsNotNull(edge, "监视器缺少 SafeEdge" + i);
                Assert.IsTrue(edge.gameObject.activeSelf, "非 Review 模式 SafeEdge" + i + " 应显示");
            }
            // 9:16 画幅下静帧尺寸应按画幅等比适配 656x368 容器
            Route("ACT_V5_ASPECT_TALL");
            Assert.IsTrue((bool)Call(stillT, null, "Apply", monitorRoot), "9:16 Sp01MonitorStill.Apply 失败");
            Vector2 fit = (Vector2)Call(prodT, null, "Fit", 656f, 368f);
            Assert.AreEqual(fit.x, stillSlot.sizeDelta.x, 1f, "9:16 静帧宽度未按画幅适配");
            Assert.AreEqual(fit.y, stillSlot.sizeDelta.y, 1f, "9:16 静帧高度未按画幅适配");
            Assert.Less(stillSlot.sizeDelta.x, stillSlot.sizeDelta.y, "9:16 静帧应为竖幅");
            Assert.AreEqual(1080f / 1920f, FilmCam().aspect, 0.0005f, "MonitorStill 后相机 aspect 被破坏");
            SetField(sessionT, null, "Layout", Enum.Parse(modeT, "Review"));
            Assert.IsTrue((bool)Call(stillT, null, "Apply", monitorRoot), "Review 下 Sp01MonitorStill.Apply 失败");
            for (int i = 0; i < 4; i++)
                Assert.IsFalse(monitorRoot.Find("SafeEdge" + i).gameObject.activeSelf, "Review 模式 SafeEdge" + i + " 应隐藏");
            SetField(sessionT, null, "Layout", Enum.Parse(modeT, "Scene"));
            Assert.IsTrue((bool)Call(stillT, null, "Apply", monitorRoot), "回到 Scene 下 Apply 失败");
            for (int i = 0; i < 4; i++)
                Assert.IsTrue(monitorRoot.Find("SafeEdge" + i).gameObject.activeSelf, "回到 Scene 后 SafeEdge" + i + " 应恢复显示");
            UnityEngine.Object.Destroy(monitorGo);
            Debug.Log("[V5STEP6] monitor still fit=" + fit + " aspect ok");

            // 设置 1:1 条目 m_SiteMotion 与设置面板底行审计
            var expT = T("V5ProductExperience");
            var exp = Get(shellT, shell, "Experience");
            var siteMotion = (Transform)Get(expT, exp, "m_SiteMotion");
            Assert.IsNotNull(siteMotion, "V5ProductExperience.m_SiteMotion 缺失");
            Assert.AreEqual("表演", V5SpatialKitLabel(siteMotion), "m_SiteMotion 文案不符");
            string topOpen = Route("ACT_V5_TOP");
            yield return WaitFrames(3);
            Assert.IsTrue((bool)Get(expT, exp, "IsTopExpanded"), "设置中心未展开: " + topOpen);
            var centerT = T("V5SettingsCenter");
            var center = UnityEngine.Object.FindAnyObjectByType(centerT, FindObjectsInactive.Include);
            Assert.IsNotNull(center, "V5SettingsCenter missing");
            Assert.IsTrue((bool)Get(centerT, center, "IsOpen"), "V5SettingsCenter 未打开");
            var centerRoot = (Transform)Get(centerT, center, "UiRoot");
            Assert.IsNotNull(centerRoot, "Settings UiRoot missing");
            Assert.IsTrue(centerRoot.gameObject.activeInHierarchy, "设置中心根未显示");
            AuditPanelLayout(centerRoot, "V5SettingsCenter", .49f, .30f);
            yield return Capture(_stamp + "_Editor_设置中心.png");
            Route("ACT_V5_TOP");
            yield return WaitFrames(2);

            // 实拍一条 A 机镜头，供备注与交接包使用
            Assert.IsTrue((bool)Call(rootT, root, "StartTake"), "StartTake 失败");
            yield return new WaitForSeconds(0.4f);
            Assert.IsTrue((bool)Call(rootT, root, "StopTake"), "StopTake 失败");
            yield return WaitFrames(4);
            var rigLoad = Call(rigT, rig, "LoadShot", "A", 0);
            Assert.IsNotNull(rigLoad, "A 机镜头未落盘");

            // 奇数自定义分辨率的成片导出必须成功（奇偶尺寸兼容性）
            GUIUtility.systemCopyBuffer = "1279x719";
            Assert.AreEqual("画幅 1279 × 719", Route("ACT_V5_ASPECT_CUSTOM"), "切回奇数自定义");
            AssertAspect("odd-export", 1279, 719);
            Call(exT, ex, "ExportTimelineVideo", 0.3f);
            yield return WaitFrames(3);
            object rec = Get(exT, ex, "recorder");
            Assert.IsNotNull(rec, "VideoRecorderController missing");
            object lastResult = null;
            float expDeadline = Time.realtimeSinceStartup + 25f;
            while (Time.realtimeSinceStartup < expDeadline)
            {
                lastResult = Get(rec.GetType(), rec, "LastResult");
                string st = lastResult != null ? (Get(lastResult.GetType(), lastResult, "State") ?? "").ToString() : "";
                bool busyRec = (bool)Get(rec.GetType(), rec, "IsRecording");
                if ((st == "Done" || st == "Failed") && !busyRec) break;
                yield return null;
            }
            Assert.IsNotNull(lastResult, "奇数分辨率成片导出无结果");
            string expState = (Get(lastResult.GetType(), lastResult, "State") ?? "").ToString();
            Assert.AreEqual("Done", expState, "奇数分辨率成片导出失败: " + (Get(lastResult.GetType(), lastResult, "ErrorMessage") ?? ""));
            string videoPath = (string)Get(lastResult.GetType(), lastResult, "AbsolutePath");
            Assert.IsTrue(!string.IsNullOrEmpty(videoPath) && File.Exists(videoPath), "奇数分辨率成片未落盘: " + videoPath);
            Debug.Log("[V5STEP6] odd video export ok " + videoPath + " bytes=" + new FileInfo(videoPath).Length);

            // 回到 16:9 做备注与混合交接包
            GUIUtility.systemCopyBuffer = "1920x1080";
            Assert.AreEqual("画幅 1920 × 1080", Route("ACT_V5_ASPECT_CUSTOM"), "切回 16:9");
            AssertAspect("16:9-back", 1920, 1080);
            GUIUtility.systemCopyBuffer = "S01|测试台词|测试动作";
            string noteRes = Route("ACT_V5_ACT_NOTE");
            yield return WaitFrames(1);
            Assert.IsTrue(noteRes.Contains("已存") && noteRes.Contains("清单共 1 镜"), "ACT_V5_ACT_NOTE 失败: " + noteRes);
            string deliver = Route("ACT_V5_ACT_DELIVER");
            yield return WaitFrames(2);
            Assert.IsTrue(deliver.StartsWith("已导出到 Exports/Hybrid_"), "ACT_V5_ACT_DELIVER 失败: " + deliver);
            string exportRoot = GetString(ex, exT, "ExportRoot");
            string dirName = deliver.Substring("已导出到 Exports/".Length).Trim();
            string dir = Path.Combine(exportRoot, dirName);
            Assert.IsTrue(Directory.Exists(dir), "交接包目录不存在: " + dir);
            string[] files = { "first.png", "last.png", "passport.json", "sequence.json", "performance.anim", "prompt.txt", "plan.json" };
            foreach (var f in files)
            {
                string p = Path.Combine(dir, f);
                Assert.IsTrue(File.Exists(p), "交接包缺文件: " + f);
                Assert.Greater(new FileInfo(p).Length, 0, "交接包文件为空: " + f);
            }
            // PNG 尺寸、非全黑、非全同
            byte[] pngFirst = File.ReadAllBytes(Path.Combine(dir, "first.png"));
            byte[] pngLast = File.ReadAllBytes(Path.Combine(dir, "last.png"));
            Assert.IsFalse(pngFirst.Length == pngLast.Length && BytesEqual(pngFirst, pngLast), "首尾参考帧完全一致");
            var px1 = LoadPixels(pngFirst, out int w1, out int h1);
            var px2 = LoadPixels(pngLast, out int w2, out int h2);
            Assert.AreEqual(1920, w1, "first.png 宽度不符");
            Assert.AreEqual(1080, h1, "first.png 高度不符");
            Assert.AreEqual(1920, w2, "last.png 宽度不符");
            Assert.AreEqual(1080, h2, "last.png 高度不符");
            int lit1 = 0, lit2 = 0, diff = 0;
            var distinct = new HashSet<int>();
            for (int i = 0; i < px1.Length; i += 4)
            {
                if (px1[i] > 16 || px1[i + 1] > 16 || px1[i + 2] > 16) lit1++;
                if (px2[i] > 16 || px2[i + 1] > 16 || px2[i + 2] > 16) lit2++;
                if (Mathf.Abs(px1[i] - px2[i]) + Mathf.Abs(px1[i + 1] - px2[i + 1]) + Mathf.Abs(px1[i + 2] - px2[i + 2]) > 24) diff++;
                distinct.Add(((px1[i] >> 4) << 8) | ((px1[i + 1] >> 4) << 4) | (px1[i + 2] >> 4));
            }
            int samples = px1.Length / 4;
            Assert.Greater(lit1, samples / 50, "first.png 接近全黑 lit=" + lit1 + "/" + samples);
            Assert.Greater(lit2, samples / 50, "last.png 接近全黑 lit=" + lit2 + "/" + samples);
            Assert.Greater(distinct.Count, 8, "first.png 画面全同色: distinct=" + distinct.Count);
            Assert.Greater(diff, 20, "首尾帧画面无差异: diff=" + diff);
            // passport.json 画幅记录
            string passport = File.ReadAllText(Path.Combine(dir, "passport.json"));
            var aes = Regex.Match(passport, "\"aspect\"\\s*:\\s*([0-9.eE+-]+)");
            Assert.IsTrue(aes.Success, "passport.json 缺少 cameraExtras.aspect");
            float passAspect = float.Parse(aes.Groups[1].Value, CultureInfo.InvariantCulture);
            Assert.AreEqual(1920f / 1080f, passAspect, 0.002f, "passport.json cameraExtras.aspect 与画幅不符");
            string seq = File.ReadAllText(Path.Combine(dir, "sequence.json"));
            Assert.IsTrue(Regex.IsMatch(seq, "\"width\"\\s*:\\s*1920") && Regex.IsMatch(seq, "\"height\"\\s*:\\s*1080"), "sequence.json 画幅字段不符");
            Assert.IsTrue(seq.Contains("\"shots\"") && seq.Contains("S01") && seq.Contains("\"dialogue\"") && seq.Contains("\"action\""), "sequence.json 镜头备注缺失");
            string prompt = File.ReadAllText(Path.Combine(dir, "prompt.txt"));
            Assert.IsTrue(prompt.Contains("S01") && prompt.Contains("测试台词") && prompt.Contains("测试动作") && prompt.Contains("1920 × 1080"), "prompt.txt 交接文本内容不全");
            string plan = File.ReadAllText(Path.Combine(dir, "plan.json"));
            Assert.IsTrue(plan.Contains("passport.json") && plan.Contains("first.png") && plan.Contains("last.png")
                          && plan.Contains("performance.anim") && plan.Contains("prompt.txt"), "plan.json 引用不全");
            string perfAnim = File.ReadAllText(Path.Combine(dir, "performance.anim"));
            Assert.IsTrue(perfAnim.Contains("AnimationClip:") && perfAnim.Contains("m_LocalPosition.x"), "performance.anim 结构异常");
            Assert.IsFalse(Regex.IsMatch(perfAnim, @"\b(NaN|Infinity)\b"), "performance.anim 含 NaN/Infinity");
            Debug.Log("[V5STEP6] hybrid dir=" + dir + " lit=" + lit1 + "/" + lit2 + " diff=" + diff + " distinct=" + distinct.Count + " aspect=" + passAspect.ToString("F4"));

            // 关闭面板 → 进入 1:1 核对 m_SiteMotion 显示
            Route("ACT_V5_ACT_CLOSE");
            yield return WaitFrames(2);
            string enter = Route("ACT_V5_W_SCALE");
            yield return WaitFrames(6);
            var siteT = T("Sp01OnSite");
            var site = UnityEngine.Object.FindAnyObjectByType(siteT);
            Assert.IsTrue((bool)Get(siteT, site, "Inside"), "进入 1:1 失败: " + enter);
            Assert.IsTrue(siteMotion.gameObject.activeInHierarchy, "1:1 片场内 m_SiteMotion 未显示");
            var cam = Camera.main;
            var smPiece = siteMotion.GetComponent(T("Sp01Piece"));
            Assert.IsNotNull(smPiece, "m_SiteMotion 缺少可点击热区");
            var smBox = siteMotion.GetComponent<BoxCollider>();
            Assert.IsNotNull(smBox, "m_SiteMotion 缺少 BoxCollider");
            Assert.GreaterOrEqual(smBox.size.y, .056f);
            Assert.IsNull(GameObject.Find("Sp01ShotTools"), "旧出片条不应遮住轻控坞");
            Assert.IsNull(GameObject.Find("OnSite_Return"), "片场不应重复显示回沙盘");
            AuditPanelLayout(siteMotion.parent, "SiteDock", .231f, .0575f);
            Vector3 smWorld = smBox.transform.TransformPoint(smBox.center);
            Assert.IsTrue(Viewport169(cam, smWorld, out var smVp) && smVp.x >= 0f && smVp.x <= 1f && smVp.y >= 0f && smVp.y <= 1f,
                "1:1 内 m_SiteMotion 超出 16:9 视口: " + smVp);
            yield return Capture(_stamp + "_Editor_1比1表演与画幅.png");
            string exit = Route("ACT_V5_W_SCALE");
            yield return WaitFrames(4);
            Assert.IsFalse((bool)Get(siteT, site, "Inside"), "退出 1:1 失败: " + exit);

            // This take must remain editable after capture. A drag previews without saving until release.
            string Desk(string id) => (string)Call(T("Sp01CommandMap"), null, "Route", "ACT_DESK_" + id);
            Route("ACT_V5_HF_FRAME");
            yield return WaitFrames(5);
            Assert.IsTrue(Desk("FRAME_NEXT").StartsWith("画幅 "));
            AssertAspect("reframe", 1080, 1920);
            var grip = GameObject.Find("FrameGrip3");
            Assert.IsNotNull(grip);
            var handle = grip.GetComponent(T("Sp01ControlDrag"));
            Assert.IsNotNull(handle);
            Vector3 start = grip.transform.position;
            Vector3 end = start + .10f * grip.transform.right;
            void Feed(UnityEngine.InputSystem.TouchPhase phase, Vector3 world) =>
                Call(handle.GetType(), handle, "Feed", phase, world);
            Feed(UnityEngine.InputSystem.TouchPhase.Began, start);
            Feed(UnityEngine.InputSystem.TouchPhase.Moved, end);
            AssertAspect("drag-preview", 1080, 1920);
            Feed(UnityEngine.InputSystem.TouchPhase.Canceled, end);
            AssertAspect("drag-cancel", 1080, 1920);
            Feed(UnityEngine.InputSystem.TouchPhase.Began, start);
            Feed(UnityEngine.InputSystem.TouchPhase.Ended, end);
            int width = (int)Get(prodT, null, "Width");
            int height = (int)Get(prodT, null, "Height");
            Assert.Greater(width / (float)height, 1f);
            AssertAspect("drag-commit", width, height);
            yield return WaitFrames(3);
            yield return Capture(_stamp + "_Editor_剪辑台裁幅.png");
            float fovBefore = FilmCam().fieldOfView;
            Assert.IsTrue(Desk("FRAME_180").Contains("单目"));
            yield return WaitFrames(5);
            var deskT = T("Sp01EditDesk");
            var desk = UnityEngine.Object.FindAnyObjectByType(deskT);
            foreach (var sector in (Texture2D[])Get(deskT, desk, "sectors")) Assert.IsNotNull(sector);
            Assert.AreEqual(fovBefore, FilmCam().fieldOfView, .001f);
            AssertAspect("180-preview", width, height);
            yield return Capture(_stamp + "_Editor_剪辑台裁幅180.png");
            Desk("FRAME_FLAT");
            Desk("CLOSE");
            Assert.IsFalse((bool)Get(deskT, desk, "IsOpen"));
            Assert.IsFalse((bool)Get(motionT, motion, "IsOpen"), "裁幅不得唤起表演卡");
        }

        static string V5SpatialKitLabel(Transform chip)
        {
            if (chip == null) return null;
            var tmp = chip.GetComponentInChildren<TMP_Text>(true);
            return tmp != null ? tmp.text : null;
        }

        static bool BytesEqual(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        static byte[] LoadPixels(byte[] png, out int width, out int height)
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            Assert.IsTrue(tex.LoadImage(png), "PNG 解码失败");
            width = tex.width;
            height = tex.height;
            var px = tex.GetPixels32();
            UnityEngine.Object.Destroy(tex);
            var raw = new byte[px.Length * 4];
            for (int i = 0; i < px.Length; i++)
            {
                raw[i * 4] = px[i].r;
                raw[i * 4 + 1] = px[i].g;
                raw[i * 4 + 2] = px[i].b;
                raw[i * 4 + 3] = px[i].a;
            }
            return raw;
        }
    }
}
