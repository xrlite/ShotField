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
    /// <summary>Step 5 验收：一键清场/恢复一致性、扇区零重叠、语音导演指令与撤销、.anim 导出、实验室探针降级。</summary>
    [TestFixture]
    public sealed class V5Step5VoiceAnimLabTests
    {
        const string OutDir = @"F:\pico\05_验证记录\2026-12\20261218_v5_emu_v01";
        string _createdProject;
        object _priorOfflineChoice;
        bool _restoredChoice;
        string _priorMode = "Beginner";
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

        static IEnumerator RealClick(string pieceId)
        {
            var cam = Camera.main;
            Assert.IsNotNull(cam, "Camera.main missing");
            var piece = FindPiece(pieceId);
            Assert.IsNotNull(piece, "可见按钮热区不存在: " + pieceId);
            Assert.IsTrue(piece.gameObject.activeInHierarchy, "按钮未激活: " + pieceId);
            var bc = piece.GetComponent<BoxCollider>();
            if (bc == null) bc = piece.GetComponentInChildren<BoxCollider>(true);
            Assert.IsNotNull(bc, "按钮缺少 BoxCollider: " + pieceId);
            Vector3 world = bc.transform.TransformPoint(bc.center);
            Assert.IsTrue(Viewport169(cam, world, out var vp), "按钮不在视野前方: " + pieceId);
            Assert.IsTrue(vp.x >= 0f && vp.x <= 1f && vp.y >= 0f && vp.y <= 1f, "按钮超出 16:9 视口: " + pieceId);
            Vector3 sp = cam.WorldToScreenPoint(world);
            var pointerT = T("Sp01PointerInput");
            var pointer = UnityEngine.Object.FindAnyObjectByType(pointerT);
            Assert.IsNotNull(pointer, "pointer missing");
            var chanT = T("Sp01SpatialChannel");
            var ch = UnityEngine.Object.FindAnyObjectByType(chanT);
            string before = Get(chanT, ch, "LastFeedback") as string;
            Call(pointerT, pointer, "TryBegin", new Vector2(sp.x, sp.y));
            yield return null;
            string after = Get(chanT, ch, "LastFeedback") as string;
            if (after == before && bc != null) Call(pointerT, pointer, "TryBegin", new Vector2(sp.x, sp.y));
            yield return null;
        }

        static bool TryQuad(Camera cam, Transform t, out Vector2[] poly)
        {
            poly = null;
            var mr = t != null ? t.GetComponent<MeshRenderer>() : null;
            if (cam == null || t == null || mr == null) return false;
            Vector3 c = t.position;
            Quaternion r = t.rotation;
            Vector3 s = t.lossyScale;
            // 面板 face 是本地 XY 平面上的矩形（X 宽、Y 高），取四角投影成屏幕四边形。
            var corners = new[]
            {
                c + r * new Vector3(-0.5f * s.x, -0.5f * s.y, 0f),
                c + r * new Vector3(0.5f * s.x, -0.5f * s.y, 0f),
                c + r * new Vector3(0.5f * s.x, 0.5f * s.y, 0f),
                c + r * new Vector3(-0.5f * s.x, 0.5f * s.y, 0f)
            };
            poly = new Vector2[4];
            for (int i = 0; i < 4; i++)
            {
                if (!Viewport169(cam, corners[i], out var vp)) return false;
                poly[i] = vp;
            }
            return true;
        }

        static float PolyOverlap(Vector2[] a, Vector2[] b)
        {
            var output = new List<Vector2>(a);
            for (int i = 0; i < b.Length && output.Count > 0; i++)
            {
                var input = new List<Vector2>(output);
                output.Clear();
                Vector2 e = b[i];
                Vector2 prev = b[(i + b.Length - 1) % b.Length];
                for (int j = 0; j < input.Count; j++)
                {
                    Vector2 cur = input[j];
                    Vector2 p = input[(j + input.Count - 1) % input.Count];
                    bool curIn = Inside(cur, prev, e);
                    bool pIn = Inside(p, prev, e);
                    if (curIn)
                    {
                        if (!pIn) output.Add(Intersect(p, cur, prev, e));
                        output.Add(cur);
                    }
                    else if (pIn) output.Add(Intersect(p, cur, prev, e));
                }
            }
            if (output.Count < 3) return 0f;
            float area = 0f;
            for (int i = 0; i < output.Count; i++)
            {
                Vector2 p = output[i];
                Vector2 q = output[(i + 1) % output.Count];
                area += p.x * q.y - q.x * p.y;
            }
            return Mathf.Abs(area) * 0.5f;
        }

        static bool Inside(Vector2 p, Vector2 a, Vector2 b)
        {
            return (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x) >= 0f;
        }

        static Vector2 Intersect(Vector2 p1, Vector2 p2, Vector2 p3, Vector2 p4)
        {
            Vector2 d1 = p2 - p1;
            Vector2 d2 = p4 - p3;
            float den = d1.x * d2.y - d1.y * d2.x;
            if (Mathf.Abs(den) < 1e-8f) return p2;
            float t = ((p3.x - p1.x) * d2.y - (p3.y - p1.y) * d2.x) / den;
            return p1 + d1 * t;
        }

        static void AuditSectorsZeroOverlap(string state)
        {
            var cam = Camera.main;
            Assert.IsNotNull(cam, "Camera.main missing");
            var faces = new List<(string name, Transform face)>();
            void AddPath(string label, string path)
            {
                var go = GameObject.Find(path);
                if (go == null || !go.activeInHierarchy) return;
                var mr = go.GetComponent<MeshRenderer>();
                if (mr != null) faces.Add((label, go.transform));
            }
            AddPath("顶栏", "[V5TopMenu]/Bar/Face");
            AddPath("高频条", "[V5HighFreqBar]/Back/Face");
            var proFace = GameObject.Find("[V5ProPanel]/Card/Face");
            AddPath("左卡", proFace != null && proFace.activeInHierarchy ? "[V5ProPanel]/Card/Face" : "[V5PhonePanel]/Card/Face");
            AddPath("腕表", "[V5WristMenuAndViewpoint]/WristCard/Face");
            var polys = new List<(string name, Vector2[] poly)>();
            foreach (var (label, face) in faces)
            {
                if (TryQuad(cam, face, out var poly))
                {
                    // 只取 Face 的渲染网格实际尺寸（Plate 用 Quad 时 localScale 即宽高；设备块 prefab 以本地缩放计）。
                    polys.Add((label, poly));
                }
            }
            Assert.GreaterOrEqual(polys.Count, 4, state + " 扇区面板不足 4 个：" + polys.Count);
            for (int i = 0; i < polys.Count; i++)
                for (int j = i + 1; j < polys.Count; j++)
                {
                    float overlap = PolyOverlap(polys[i].poly, polys[j].poly);
                    Assert.Less(overlap, 0.0005f, state + " 常驻面板碰撞包络相交: " + polys[i].name + " vs " + polys[j].name + " overlap=" + overlap.ToString("F5"));
                }
        }

        static void AuditNoTextOverflowIncludingNew()
        {
            string[] roots = { "[V5VoiceDirector]", "[V5LabEntrances]", "[V5ModelConfigPanel]" };
            foreach (var name in roots)
            {
                var r = GameObject.Find(name);
                if (r == null) continue;
                foreach (var tmp in r.GetComponentsInChildren<TMP_Text>(false))
                {
                    if (tmp == null || !tmp.enabled || string.IsNullOrWhiteSpace(tmp.text)) continue;
                    Assert.IsFalse(tmp.isTextOverflowing, "V5 文案溢出：" + tmp.text + " @ " + name);
                }
            }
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
            File.WriteAllBytes(Path.Combine(OutDir, fileName), tex.EncodeToPNG());
            UnityEngine.Object.Destroy(rt);
            UnityEngine.Object.Destroy(tex);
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
                var expT = PlayModeTestHelpers.FindTypeByName("V5ProductExperience");
                var uxT = PlayModeTestHelpers.FindTypeByName("V5UxMode");
                if (expT != null && uxT != null)
                {
                    var exp = UnityEngine.Object.FindAnyObjectByType(expT);
                    if (exp != null) Call(expT, exp, "SetMode", Enum.Parse(uxT, _priorMode));
                }
                var shellT = PlayModeTestHelpers.FindTypeByName("V5StudioShellBridge");
                if (shellT != null)
                {
                    var shell = UnityEngine.Object.FindAnyObjectByType(shellT);
                    if (shell != null)
                    {
                        if ((bool)Get(shellT, shell, "ChromeCleared")) Call(shellT, null, "Route", "ACT_V5_CLEAR");
                        Call(shellT, null, "Route", "ACT_V5_VOICE_CLOSE");
                        Call(shellT, null, "Route", "ACT_V5_LAB_CLOSE");
                    }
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

        [UnityTest]
        public IEnumerator Step5_ClearRestore_Voice_Lab_SectorAndAnim_AllPass()
        {
            LogAssert.ignoreFailingMessages = true;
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

            var shellT = T("V5StudioShellBridge");
            var shell = UnityEngine.Object.FindAnyObjectByType(shellT);
            Assert.IsNotNull(shell, "V5StudioShellBridge missing");
            var expT = T("V5ProductExperience");
            var exp = Get(shellT, shell, "Experience");
            var voiceT = T("V5VoiceDirector");
            var voice = Get(shellT, shell, "Voice");
            var labT = T("V5LabEntrances");
            var lab = Get(shellT, shell, "LabEntrances");
            Assert.IsNotNull(voice, "V5VoiceDirector missing");
            Assert.IsNotNull(lab, "V5LabEntrances missing");
            Call(expT, exp, "SetMode", Enum.Parse(T("V5UxMode"), "Beginner"));
            yield return WaitFrames(4);

            var highRoot = (Transform)Get(expT, exp, "HighFreqRoot");
            var phoneRoot = (Transform)Get(expT, exp, "PhoneRoot");
            var topRoot = (Transform)Get(expT, exp, "TopRoot");
            var wristT = T("V5WristMenuAndViewpoint");
            var wrist = Get(shellT, shell, "Wrist");
            var wristRoot = (Transform)Get(wristT, wrist, "WristRoot");
            Assert.IsTrue(highRoot.gameObject.activeInHierarchy && phoneRoot.gameObject.activeInHierarchy && topRoot.gameObject.activeInHierarchy,
                "workspace HUD active before clear");

            // 0) 扇区零重叠：手机模式常驻面板碰撞包络互不相交
            AuditSectorsZeroOverlap("手机常态");

            // 1) 一键清场 → 只留恢复入口 → 恢复后位置/可见性与清场前一致
            Vector3 highBefore = highRoot.position, phoneBefore = phoneRoot.position, wristBefore = wristRoot.position, topBefore = topRoot.position;
            yield return RealClick("ACT_V5_CLEAR");
            yield return WaitFrames(4);
            Assert.IsTrue((bool)Get(shellT, shell, "ChromeCleared"), "chrome cleared state");
            Assert.IsFalse(highRoot.gameObject.activeInHierarchy, "clear hides high-freq bar");
            Assert.IsFalse(phoneRoot.gameObject.activeInHierarchy, "clear hides phone card");
            Assert.IsFalse(topRoot.gameObject.activeInHierarchy, "clear hides top bar");
            Assert.IsFalse(wristRoot.gameObject.activeInHierarchy, "clear hides wrist menu");
            var restorePiece = FindPiece("ACT_V5_CLEAR");
            Assert.IsNotNull(restorePiece, "restore entry must be visible after clear");
            var restoreLabel = restorePiece.GetComponentInChildren<TextMeshPro>(true);
            Assert.IsNotNull(restoreLabel, "restore label missing");
            Assert.AreEqual("恢复工作台", restoreLabel.text, "clear state shows restore workbench entry");
            yield return Capture("20261218_V5Step5_09_一键清场.png");
            yield return RealClick("ACT_V5_CLEAR");
            yield return WaitFrames(4);
            Assert.IsFalse((bool)Get(shellT, shell, "ChromeCleared"), "chrome restored");
            Assert.IsTrue(highRoot.gameObject.activeInHierarchy && phoneRoot.gameObject.activeInHierarchy
                          && topRoot.gameObject.activeInHierarchy && wristRoot.gameObject.activeInHierarchy, "HUD visible after restore");
            Assert.Less(Vector3.Distance(highBefore, highRoot.position), 0.01f, "high bar position restored identical");
            Assert.Less(Vector3.Distance(phoneBefore, phoneRoot.position), 0.01f, "phone card position restored identical");
            Assert.Less(Vector3.Distance(wristBefore, wristRoot.position), 0.01f, "wrist position restored identical");
            Assert.Less(Vector3.Distance(topBefore, topRoot.position), 0.01f, "top bar position restored identical");

            // 2) 先用真实入口生成画布/镜头节点，供 @剧本 改近景 路由使用
            yield return RealClick("ACT_V5_W_AI");
            yield return WaitFrames(6);
            var canvasT = T("V5SpatialCanvasArc");
            var canvas = Get(shellT, shell, "Canvas");
            Assert.IsTrue((bool)Get(canvasT, canvas, "IsOpen"), "AI 设想片场 opens canvas for retake node");
            yield return RealClick("ACT_V5_CANVAS");
            yield return WaitFrames(4);
            Assert.IsFalse((bool)Get(canvasT, canvas, "IsOpen"), "canvas closed before voice flow");
            Assert.IsTrue(highRoot.gameObject.activeInHierarchy && phoneRoot.gameObject.activeInHierarchy,
                "workspace restored after canvas closes");

            // 弹窗自动清场：打开设置/语音/实验室时 HUD 退场，关闭后恢复
            yield return RealClick("ACT_V5_TOP");
            yield return WaitFrames(3);
            Assert.IsTrue((bool)Get(expT, exp, "IsTopExpanded"), "top expanded");
            Assert.IsFalse(highRoot.gameObject.activeInHierarchy, "settings overlay auto-hides HUD");
            // 语音导演：从展开的设置面板点入（弹出即自动清场）
            yield return RealClick("ACT_V5_VOICE");
            yield return WaitFrames(3);
            Assert.IsTrue((bool)Get(voiceT, voice, "IsOpen"), "voice panel open");
            Assert.IsFalse(topRoot.gameObject.activeInHierarchy, "voice overlay hides top bar");
            Assert.IsFalse(phoneRoot.gameObject.activeInHierarchy, "voice overlay hides phone card");
            string modeLabel = Get(voiceT, voice, "ModeLabel") as string ?? "";
            Assert.IsTrue(modeLabel.Contains("离线文本指令模式") || modeLabel.Contains("麦克风"), "voice mode label honest: " + modeLabel);

            // 语音指令：开拍 → 停 → 切机位 B → 演员右移 → 撤销 → 改近景
            var railT = T("Sp01ToolRail");
            Call(voiceT, voice, "ExecuteTranscript", "开拍");
            yield return WaitFrames(3);
            Assert.IsTrue((bool)Get(railT, null, "Recording"), "voice 开拍 starts recording");
            Call(voiceT, voice, "ExecuteTranscript", "停");
            yield return WaitFrames(4);
            Assert.IsFalse((bool)Get(railT, null, "Recording"), "voice 停 stops recording");

            var rigT = T("Sp01ShotRig");
            var rig = UnityEngine.Object.FindAnyObjectByType(rigT);
            Assert.IsNotNull(rig, "ShotRig missing");
            string camBefore = (string)Get(rigT, rig, "ActiveCamera");
            Call(voiceT, voice, "ExecuteTranscript", "切换到机位 B");
            yield return WaitFrames(3);
            Assert.AreEqual("B", (string)Get(rigT, rig, "ActiveCamera"), "voice switch to camera B");
            Call(voiceT, voice, "ExecuteTranscript", camBefore == "A" ? "切到机位 A" : "切到机位 B");
            yield return WaitFrames(2);

            var actorT = T("Sp01WorldItem");
            var actors = UnityEngine.Object.FindObjectsByType(actorT, FindObjectsInactive.Exclude);
            Component actor = null;
            foreach (var a in actors)
            {
                var c = a as Component;
                if (c != null && (Get(actorT, c, "Source") as string) == "actor") { actor = c; break; }
            }
            Assert.IsNotNull(actor, "lead actor missing");
            Vector3 actorBefore = actor.transform.position;
            string moveRes = (string)Call(voiceT, voice, "ExecuteTranscript", "让演员向右挪一点");
            yield return WaitFrames(3);
            Assert.IsTrue(moveRes.Contains("可撤销"), "voice actor move result: " + moveRes);
            Assert.Greater(Vector3.Distance(actorBefore, actor.transform.position), 0.01f, "voice 右移 changes actor position");
            string undoRes = (string)Call(voiceT, voice, "ExecuteTranscript", "撤销");
            yield return WaitFrames(3);
            Assert.IsTrue(undoRes.Contains("撤销"), "voice undo result: " + undoRes);
            Assert.Less(Vector3.Distance(actorBefore, actor.transform.position), 0.01f, "voice 撤销 restores actor position");

            string retakeRes = (string)Call(voiceT, voice, "ExecuteTranscript", "@剧本 帮我把这镜改近景");
            yield return WaitFrames(4);
            var retakeT = T("V5TargetedRetakeFlow");
            var retake = Get(shellT, shell, "RetakeFlow");
            Assert.IsTrue((bool)Get(retakeT, retake, "IsOpen"), "voice 改近景 opens retake flow: " + retakeRes);
            yield return Capture("20261218_V5Step5_10_语音导演.png");
            Call(shellT, null, "Route", "ACT_V5_RT_CLOSE");
            yield return WaitFrames(3);
            Call(voiceT, voice, "ExecuteTranscript", "关闭");
            yield return WaitFrames(4);
            Assert.IsTrue(highRoot.gameObject.activeInHierarchy && topRoot.gameObject.activeInHierarchy && phoneRoot.gameObject.activeInHierarchy,
                "workspace restored after voice overlay closes");

            // 3) 实验室：探针分级 + 手眼捕捉降级代理 + 多人排戏入口
            string probe = (string)Call(labT, lab, "ProbeReport");
            Assert.IsTrue(probe.Contains("hand=") && probe.Contains("eye="), "probe reports actual values: " + probe);
            Assert.IsTrue(probe.Contains("模拟器/桌面代理模式") || probe.Contains("XRHand 真机"), "probe grades hand path: " + probe);
            Assert.IsTrue(probe.Contains("无真机眼动硬件") || probe.Contains("EyeTracking 真机"), "probe grades eye path: " + probe);
            yield return RealClick("ACT_V5_TOP");
            yield return WaitFrames(2);
            yield return RealClick("ACT_V5_LAB");
            yield return WaitFrames(3);
            Assert.IsTrue((bool)Get(labT, lab, "IsOpen"), "lab panel open");
            string labTexts = string.Join(" | ", CollectTexts((Transform)Get(labT, lab, "UiRoot")));
            Assert.IsTrue(labTexts.Contains("多人同场排戏（实验）") && labTexts.Contains("手眼动作捕捉"), "lab entries visible: " + labTexts);
            yield return RealClick("ACT_V5_LAB_MOCAP");
            yield return WaitFrames(2);
            Assert.IsTrue((bool)Get(labT, lab, "ProxyDriveActive"), "mocap proxy drive active");
            yield return RealClick("ACT_V5_LAB_MOCAP");
            yield return WaitFrames(2);
            Assert.IsFalse((bool)Get(labT, lab, "ProxyDriveActive"), "mocap proxy drive toggled off");
            yield return RealClick("ACT_V5_LAB_NET");
            yield return WaitFrames(3);
            Assert.IsTrue((Get(labT, lab, "LastNote") as string).Contains("多人同场排戏"), "lab net entry invoked");
            Call(T("Sp01CommandMap"), null, "Route", "ACT_NET_TOGGLE");
            yield return WaitFrames(3);
            yield return Capture("20261218_V5Step5_11_实验室能力.png");
            yield return RealClick("ACT_V5_LAB_CLOSE");
            yield return WaitFrames(4);
            Assert.IsTrue(highRoot.gameObject.activeInHierarchy, "workspace restored after lab closes");
            AuditNoTextOverflowIncludingNew();

            // 4) .anim 导出：桥 ExportPerformanceToUnityAnim 落盘标准 AnimationClip YAML
            var exT = T("Sp01ExportBridge");
            var ex = UnityEngine.Object.FindAnyObjectByType(exT);
            Assert.IsNotNull(ex, "ExportBridge missing");
            string animPath = (string)Call(exT, ex, "ExportPerformanceToUnityAnim", "");
            Assert.IsFalse(string.IsNullOrEmpty(animPath), ".anim export returns path");
            Assert.IsTrue(File.Exists(animPath), ".anim file exists: " + animPath);
            string animText = File.ReadAllText(animPath);
            Assert.IsTrue(animText.Contains("AnimationClip:") && animText.Contains("m_LocalPosition.x"), ".anim YAML structure valid");
            Debug.Log("[V5STEP5] anim=" + animPath + " bytes=" + new FileInfo(animPath).Length);

            // 5) 专业模式扇区零重叠复核
            Call(expT, exp, "SetMode", Enum.Parse(T("V5UxMode"), "Pro"));
            yield return WaitFrames(4);
            AuditSectorsZeroOverlap("专业常态");
            Call(expT, exp, "SetMode", Enum.Parse(T("V5UxMode"), "Beginner"));
            yield return WaitFrames(3);
        }

        static List<string> CollectTexts(Transform root)
        {
            var list = new List<string>();
            if (root == null) return list;
            foreach (var tmp in root.GetComponentsInChildren<TMP_Text>(true))
                if (tmp != null && !string.IsNullOrWhiteSpace(tmp.text)) list.Add(tmp.text);
            return list;
        }
    }
}
