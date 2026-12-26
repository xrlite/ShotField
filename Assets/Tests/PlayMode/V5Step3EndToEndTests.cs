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
    public sealed class V5Step3EndToEndTests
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
            Debug.Log("[V5STEP3] capture " + path);
        }

        static Component FindPieceByIdPrefix(string prefix, string titleContains = null)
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

        static Component FindViewpoint(string cameraId)
        {
            var vpT = T("V5ViewpointCamera");
            var all = UnityEngine.Object.FindObjectsByType(vpT, FindObjectsInactive.Exclude);
            for (int i = 0; i < all.Length; i++)
            {
                var comp = all[i] as Component;
                if (comp == null) continue;
                if ((Get(vpT, comp, "cameraId") as string) == cameraId) return comp;
            }
            return null;
        }

        static Component FindLockedSubjectCard()
        {
            var pieceT = T("Sp01Piece");
            var all = UnityEngine.Object.FindObjectsByType(pieceT, FindObjectsInactive.Exclude);
            for (int i = 0; i < all.Length; i++)
            {
                var comp = all[i] as Component;
                if (comp == null) continue;
                string id = Get(pieceT, comp, "pieceId") as string;
                if (string.IsNullOrEmpty(id) || !id.StartsWith("ACT_V5_NODE_node.subject.", StringComparison.Ordinal)) continue;
                foreach (var tmp in comp.GetComponentsInChildren<TMP_Text>(true))
                    if (tmp != null && !string.IsNullOrEmpty(tmp.text) && tmp.text.Contains("雨伞")) return comp;
            }
            return null;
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
        public IEnumerator Step3_EndToEnd_OfflineFlow_AllPass()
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
                var rootT = T("Sp01Root");
                var root = Get(rootT, null, "Instance");
                Assert.IsNotNull(root, "Sp01Root not ready");
                var shellT = T("V5StudioShellBridge");
                var shell = UnityEngine.Object.FindAnyObjectByType(shellT);
                Assert.IsNotNull(shell, "V5StudioShellBridge missing");
                yield return WaitFrames(3);
                var kernelT = T("V5HarnessKernel");
                var kernel = Get(kernelT, null, "Shared");
                Assert.IsNotNull(kernel, "Kernel missing");
                string proj = (string)Get(shellT, shell, "ActiveProjectId") ?? (string)Call(shellT, shell, "ActiveProjectId");
                if (string.IsNullOrEmpty(proj)) proj = (string)Get(kernelT, kernel, "ActiveProjectId");
                if (string.IsNullOrEmpty(proj)) proj = (string)Call(shellT, shell, "ActiveProjectId");
                // 直接调用 public 方法取 projectId（反射属性/方法二选一）
                try { proj = (string)Call(shellT, shell, "ActiveProjectId"); } catch { }
                Assert.IsFalse(string.IsNullOrEmpty(proj), "project id missing");

                // 1) 一句话离线生成 → 一键 AI 粗剪落入多轨时间线
                string aiNote = (string)Call(shellT, null, "Route", "ACT_V5_AI");
                yield return WaitFrames(6);
                Assert.IsTrue(aiNote.Contains("AI 设想片场") && !aiNote.Contains("失败"), "AI 设想片场 failed: " + aiNote);
                var canvasT = T("V5SpatialCanvasArc");
                var canvas = Get(shellT, shell, "Canvas");
                Assert.GreaterOrEqual((int)Get(canvasT, canvas, "NodeCount"), 6, "canvas nodes missing");

                var panelT = T("V5TimelineAutoCutPanel");
                var panel = Get(shellT, shell, "TimelinePanel");
                string cutNote = (string)Call(shellT, null, "Route", "ACT_V5_TL_CUT_BALANCED");
                yield return WaitFrames(6);
                Assert.IsTrue(cutNote.Contains("AI 粗剪") && !cutNote.Contains("失败"), "AI autocut failed: " + cutNote);
                Assert.IsTrue((bool)Get(panelT, panel, "IsOpen"), "timeline panel must open");
                var tl = Get(panelT, panel, "Timeline");
                Assert.IsNotNull(tl, "timeline missing");
                var teT = T("RoughCutTimelineDto");
                var vt = Get(teT, tl, "VideoTrack");
                var st = Get(teT, tl, "SubtitleTrack");
                var at = Get(teT, tl, "AudioTrack");
                Assert.IsNotNull(vt, "video track missing");
                Assert.IsNotNull(st, "subtitle track missing");
                Assert.IsNotNull(at, "audio track missing");
                var clips = Get(vt.GetType(), vt, "clips") as System.Collections.IList;
                Assert.GreaterOrEqual(clips.Count, 2, "must have >=2 clips");
                var subs = Get(st.GetType(), st, "subtitles") as System.Collections.IList;
                var beats = Get(at.GetType(), at, "beats") as System.Collections.IList;
                Assert.GreaterOrEqual(subs.Count, 1, "subtitle placeholders missing");
                Assert.GreaterOrEqual(beats.Count, 1, "bgm beats missing");
                yield return WaitFrames(4);
                yield return Capture("20261217_2230_V5Step3_01_AI粗剪多轨时间线.png");
                // 打开时间轴时，左右卡/腕表/高频条必须自动退场，禁止压住弹窗底部按钮。
                var expT = T("V5ProductExperience");
                var exp = Get(shellT, shell, "Experience");
                Assert.IsFalse(((Transform)Get(expT, exp, "HighFreqRoot")).gameObject.activeInHierarchy, "timeline modal hides high-freq bar");
                Assert.IsFalse(((Transform)Get(expT, exp, "PhoneRoot")).gameObject.activeInHierarchy, "timeline modal hides phone card");
                Assert.IsFalse(((Transform)Get(expT, exp, "ProRoot")).gameObject.activeInHierarchy, "timeline modal hides pro card");
                Assert.IsFalse((bool)Get(canvasT, canvas, "IsOpen"), "opening timeline auto-collapses canvas overlay");
                var wristT0 = T("V5WristMenuAndViewpoint");
                var wrist0 = Get(shellT, shell, "Wrist");
                Assert.IsFalse(((Transform)Get(wristT0, wrist0, "WristRoot")).gameObject.activeInHierarchy, "timeline modal hides wrist menu");
                string tlSaveNote = (string)Call(shellT, null, "Route", "ACT_V5_TL_SAVE");
                yield return WaitFrames(2);
                Assert.IsTrue(tlSaveNote.Contains("保存"), "timeline save passport chain: " + tlSaveNote);
                string tlExportNote = (string)Call(shellT, null, "Route", "ACT_V5_TL_EXPORT");
                yield return WaitFrames(2);
                Assert.IsTrue(tlExportNote.Contains("导出"), "timeline 16:9 reference export chain: " + tlExportNote);

                // 2) 人类手工精剪：第 1 条 Clip 入出点裁剪 + A/B、字幕、顺序、删减、锁定；并锁定 1 个主体
                string selNote = (string)Call(shellT, null, "Route", "ACT_V5_TL_SELECT_0");
                yield return WaitFrames(2);
                var clip0 = clips[0];
                Type clip0Type = clip0.GetType();
                float srcInBefore = (float)Get(clip0Type, clip0, "sourceIn");
                float durBefore = (float)Get(clip0Type, clip0, "duration");
                string clip0Id = Get(clip0Type, clip0, "clipId") as string;
                string trim1 = (string)Call(shellT, null, "Route", "ACT_V5_TL_TRIM_IN_PLUS");
                yield return null;
                string trim2 = (string)Call(shellT, null, "Route", "ACT_V5_TL_TRIM_OUT_MINUS");
                yield return WaitFrames(2);
                float trimIn = (float)Get(clip0Type, clip0, "sourceIn");
                float trimDur = (float)Get(clip0Type, clip0, "duration");
                Assert.Greater(trimIn, srcInBefore + 0.01f, "trim in must move: " + trim1);
                Assert.Less(trimDur, durBefore - 0.01f, "trim out must shorten: " + trim2);
                Assert.IsTrue((bool)Get(clip0Type, clip0, "humanEdited"), "humanEdited flag must set");

                string camBefore = Get(clip0Type, clip0, "camera") as string;
                Call(shellT, null, "Route", "ACT_V5_TL_CAM");
                yield return null;
                string camAfter = Get(clip0Type, clip0, "camera") as string;
                Assert.AreNotEqual(camBefore, camAfter, "A/B camera toggle must work");
                Call(shellT, null, "Route", "ACT_V5_TL_CAM");
                yield return null;
                string subBefore = null;
                var sub0 = subs[0];
                subBefore = Get(sub0.GetType(), sub0, "text") as string;
                Call(shellT, null, "Route", "ACT_V5_TL_SUB");
                yield return null;
                string subAfter = Get(sub0.GetType(), sub0, "text") as string;
                Assert.AreNotEqual(subBefore, subAfter, "subtitle edit must work");
                Call(shellT, null, "Route", "ACT_V5_TL_MOVE_RIGHT");
                yield return null;
                Assert.AreEqual(1, (int)Get(panelT, panel, "SelectedIndex"), "move right must reorder selection");
                Call(shellT, null, "Route", "ACT_V5_TL_MOVE_LEFT");
                yield return null;
                Assert.AreEqual(0, (int)Get(panelT, panel, "SelectedIndex"), "move left must restore order");
                Call(shellT, null, "Route", "ACT_V5_TL_SELECT_1");
                yield return null;
                Call(shellT, null, "Route", "ACT_V5_TL_LOCK");
                yield return null;
                var clip1Obj = clips[1];
                Assert.IsTrue((bool)Get(clip1Obj.GetType(), clip1Obj, "locked"), "clip lock must set");
                string delRefused = (string)Call(shellT, null, "Route", "ACT_V5_TL_DEL");
                yield return null;
                Assert.IsTrue(delRefused.Contains("锁定"), "locked clip delete must refuse: " + delRefused);
                Assert.GreaterOrEqual(clips.Count, 2, "locked clip must stay");
                Call(shellT, null, "Route", "ACT_V5_TL_LOCK");
                yield return null;
                Call(shellT, null, "Route", "ACT_V5_TL_SELECT_0");
                yield return null;

                // 锁定 1 个主体（雨伞）
                var vault = Get(kernelT, kernel, "Vault");
                var vaultT = vault.GetType();
                var entries = Call(vaultT, vault, "ListProject", proj) as System.Collections.IEnumerable;
                string lockedSubjectId = null;
                string lockedSubjectName = null;
                foreach (var e in entries)
                {
                    string kind = Get(e.GetType(), e, "kind") as string;
                    if (kind != "Prop") continue;
                    lockedSubjectId = Get(e.GetType(), e, "id") as string;
                    lockedSubjectName = Get(e.GetType(), e, "displayName") as string;
                    break;
                }
                Assert.IsNotNull(lockedSubjectId, "must find umbrella subject to lock");
                Call(kernelT, kernel, "SetSubjectLocked", proj, lockedSubjectId, true);
                yield return null;
                Assert.IsTrue((bool)Call(vaultT, vault, "IsLocked", proj, lockedSubjectId), "subject must be locked");

                // 3) @引用 定点重拍 + 影响确认单 + 预演闸门
                Call(shellT, null, "Route", "ACT_V5_TL_CLOSE");
                yield return WaitFrames(2);
                Call(shellT, null, "Route", "ACT_V5_CANVAS");
                yield return WaitFrames(4);
                Assert.IsTrue((bool)Get(canvasT, canvas, "IsOpen"), "canvas reopens for node selection");
                var scriptCard = FindPieceByIdPrefix("ACT_V5_NODE_node.script.");
                Assert.IsNotNull(scriptCard, "Script canvas card missing");
                string scriptCardId = Get(T("Sp01Piece"), scriptCard, "pieceId") as string;
                Call(shellT, null, "Route", scriptCardId);
                yield return WaitFrames(3);
                var retakeT = T("V5TargetedRetakeFlow");
                var retake = Get(shellT, shell, "RetakeFlow");
                string openNote = (string)Call(shellT, null, "Route", "ACT_V5_RETAKE");
                yield return WaitFrames(3);
                Assert.IsTrue(openNote.Contains("检查完成") && openNote.Contains("跳过"), "retake open note: " + openNote);
                Assert.IsFalse((bool)Get(canvasT, canvas, "IsOpen"), "opening retake auto-collapses canvas overlay");
                Assert.IsTrue((bool)Get(retakeT, retake, "IsOpen"), "retake card must open");
                var ticket = Get(retakeT, retake, "Ticket");
                var affected = Get(ticket.GetType(), ticket, "affected") as System.Collections.IList;
                var skipped = Get(ticket.GetType(), ticket, "skippedIds") as System.Collections.IList;
                Assert.GreaterOrEqual(affected.Count, 2, "impact list must include downstream nodes");
                Assert.GreaterOrEqual(skipped.Count, 1, "locked subject must be skipped");
                Assert.AreEqual(0, (int)Get(ticket.GetType(), ticket, "estimatedOnlineSteps"), "offline mode must estimate 0 online steps");
                Assert.IsTrue((Get(ticket.GetType(), ticket, "route") as string).Contains("离线"), "route must be offline");
                bool foundSkippedUmbrella = false;
                foreach (var item in affected)
                {
                    string title = Get(item.GetType(), item, "title") as string;
                    bool isSkipped = (bool)Get(item.GetType(), item, "skipped");
                    if (!string.IsNullOrEmpty(title) && title.Contains("雨伞") && isSkipped) foundSkippedUmbrella = true;
                }
                Assert.IsTrue(foundSkippedUmbrella, "locked umbrella subject must be marked skipped");
                var graph = Call(kernelT, kernel, "CanvasFor", proj);
                string scriptNodeId = FindNodeIdByTitle(graph, "剧本纲要");
                var scriptNode = Call(graph.GetType(), graph, "FindNode", scriptNodeId);
                Assert.IsNotNull(scriptNode, "script node missing");
                string bodyBefore = Get(scriptNode.GetType(), scriptNode, "body") as string;

                string previewNote = (string)Call(shellT, null, "Route", "ACT_V5_RT_PREVIEW");
                yield return WaitFrames(4);
                Assert.IsTrue((bool)Get(retakeT, retake, "Previewing"), "preview gate must be active: " + previewNote);
                string bodyDuringPreview = Get(scriptNode.GetType(), scriptNode, "body") as string;
                Assert.AreEqual(bodyBefore, bodyDuringPreview, "preview must not write project state");
                yield return Capture("20261218_V5Step5_04_打开定点重拍.png");
                string confirmNote = (string)Call(shellT, null, "Route", "ACT_V5_RT_CONFIRM");
                yield return WaitFrames(4);
                Assert.IsTrue((bool)Get(retakeT, retake, "Committed"), "confirm must commit: " + confirmNote);
                string bodyAfter = Get(scriptNode.GetType(), scriptNode, "body") as string;
                Assert.AreNotEqual(bodyBefore, bodyAfter, "confirmed retake must write node state");
                Assert.IsTrue(bodyAfter.Contains("重拍"), "retake tag missing");

                // 4) 一键撤销 AI：回滚重拍状态，人工精剪结果不被破坏
                string undoNote = (string)Call(shellT, null, "Route", "ACT_V5_UNDO");
                yield return WaitFrames(4);
                Assert.IsTrue(undoNote.Contains("撤销"), "undo note: " + undoNote);
                string bodyAfterUndo = Get(scriptNode.GetType(), scriptNode, "body") as string;
                Assert.AreEqual(bodyBefore, bodyAfterUndo, "undo must rollback retake node state");
                Assert.IsFalse((bool)Get(retakeT, retake, "Committed"), "retake committed flag must rollback");
                Assert.AreEqual(trimIn, (float)Get(clip0Type, clip0, "sourceIn"), "human trim IN must survive AI undo");
                Assert.AreEqual(trimDur, (float)Get(clip0Type, clip0, "duration"), "human trim duration must survive AI undo");
                Assert.IsTrue((bool)Get(clip0Type, clip0, "humanEdited"), "humanEdited must survive AI undo");
                Assert.AreEqual(subAfter, Get(sub0.GetType(), sub0, "text") as string, "subtitle edit must survive AI undo");
                Assert.IsTrue((bool)Call(vaultT, vault, "IsLocked", proj, lockedSubjectId), "subject lock must survive AI undo");
                Call(shellT, null, "Route", "ACT_V5_RT_CLOSE");
                yield return WaitFrames(2);

                // 5) 腕表 6 项高频动作（先把磁吸归一到贴地，避免 PlayerPrefs 受上一轮测试影响）
                var snapEnumT = T("V5SnapLevel");
                if (snapEnumT != null) Call(shellT, shell, "SetSnapMode", System.Enum.Parse(snapEnumT, "Ground"));
                var wristT = T("V5WristMenuAndViewpoint");
                var wrist = Get(shellT, shell, "Wrist");
                string snap = (string)Call(shellT, null, "Route", "ACT_V5_W_SNAP");
                yield return null;
                Assert.AreEqual("Grid", Get(shellT, shell, "SnapMode").ToString(), "wrist snap cycle: " + snap);
                string snap2 = (string)Call(shellT, null, "Route", "ACT_V5_W_SNAP");
                Assert.IsTrue(snap2.Contains("磁吸"), "wrist snap note: " + snap2);
                yield return null;

                string scaleIn = (string)Call(shellT, null, "Route", "ACT_V5_W_SCALE");
                yield return WaitFrames(6);
                Assert.IsTrue((bool)Get(rootT, root, "IsOneToOne"), "wrist 1:1 enter failed: " + scaleIn);
                string scaleOut = (string)Call(shellT, null, "Route", "ACT_V5_W_SCALE");
                yield return WaitFrames(6);
                Assert.IsFalse((bool)Get(rootT, root, "IsOneToOne"), "wrist back to sandbox failed: " + scaleOut);

                bool csBefore = (bool)Get(canvasT, canvas, "IsOpen");
                Call(shellT, null, "Route", "ACT_V5_W_CANVAS");
                yield return WaitFrames(3);
                Assert.AreNotEqual(csBefore, (bool)Get(canvasT, canvas, "IsOpen"), "wrist canvas toggle must work");
                if (!(bool)Get(canvasT, canvas, "IsOpen"))
                {
                    Call(shellT, null, "Route", "ACT_V5_W_CANVAS");
                    yield return WaitFrames(3);
                }
                string wristAi = (string)Call(shellT, null, "Route", "ACT_V5_W_AI");
                yield return WaitFrames(3);
                Assert.IsTrue(wristAi.Contains("AI 设想片场"), "wrist AI note: " + wristAi);
                Assert.AreEqual(trimIn, (float)Get(clip0Type, clip0, "sourceIn"), "wrist AI must protect human trim");
                if ((bool)Get(panelT, panel, "IsOpen"))
                {
                    Call(shellT, null, "Route", "ACT_V5_TL_CLOSE");
                    yield return WaitFrames(2);
                }
                string saveNote = (string)Call(shellT, null, "Route", "ACT_V5_W_SAVE");
                yield return WaitFrames(2);
                Assert.IsTrue(saveNote.Contains("保存"), "wrist save note: " + saveNote);

                // 6) 实体视点相机：抓取/选择、FOV、复制、走入/切出、删除保护与撤销
                yield return WaitFrames(4);
                int vpCount = (int)Get(wristT, wrist, "ViewpointCount");
                Assert.GreaterOrEqual(vpCount, 2, "A/B viewpoint props must exist");
                var vpA = FindViewpoint("A");
                Assert.IsNotNull(vpA, "Viewpoint A missing");
                var pointerT = T("Sp01PointerInput");
                var pointer = UnityEngine.Object.FindAnyObjectByType(pointerT);
                Assert.IsNotNull(pointer, "pointer missing");
                Assert.IsTrue((bool)Call(pointerT, pointer, "BeginAt", vpA.gameObject), "grab viewpoint A failed");
                yield return null;
                Call(pointerT, pointer, "CancelDrag");
                yield return WaitFrames(2);
                var activeVp = Get(wristT, wrist, "ActiveViewpoint");
                Assert.AreEqual(vpA, activeVp, "viewpoint A must become active on selection");
                float fovBefore = (float)Get(vpA.GetType(), vpA, "fovDeg");
                Call(shellT, null, "Route", "ACT_V5_VP_FOV_PLUS");
                yield return null;
                float fovAfter = (float)Get(vpA.GetType(), vpA, "fovDeg");
                Assert.Greater(fovAfter, fovBefore + 0.5f, "FOV+ must adjust viewpoint");
                Call(shellT, null, "Route", "ACT_V5_VP_FOV_MINUS");
                yield return null;
                Assert.Less((float)Get(vpA.GetType(), vpA, "fovDeg"), fovAfter - 0.5f, "FOV- must adjust viewpoint");

                int beforeCopy = (int)Get(wristT, wrist, "ViewpointCount");
                string copyNote = (string)Call(shellT, null, "Route", "ACT_V5_VP_COPY");
                yield return WaitFrames(3);
                Assert.AreEqual(beforeCopy + 1, (int)Get(wristT, wrist, "ViewpointCount"), "viewpoint copy failed: " + copyNote);
                var copyVp = Get(wristT, wrist, "ActiveViewpoint") as Component;
                Assert.IsNotNull(copyVp, "copied viewpoint must become active");
                Assert.IsTrue((bool)Get(copyVp.GetType(), copyVp, "isCopy"), "copied viewpoint must flag isCopy");

                // 截图 3：腕表快捷菜单 + 实体视点相机（先收画布与其它浮层）
                if ((bool)Get(canvasT, canvas, "IsOpen"))
                {
                    Call(shellT, null, "Route", "ACT_V5_W_CANVAS");
                    yield return WaitFrames(3);
                }
                yield return WaitFrames(4);
                yield return Capture("20261218_V5Step5_05_腕表快捷菜单与实体视点相机.png");

                string walkNote = (string)Call(shellT, null, "Route", "ACT_V5_VP_WALKIN");
                yield return WaitFrames(6);
                Assert.IsTrue((bool)Get(rootT, root, "IsOneToOne"), "walk into viewfinder must enter 1:1: " + walkNote);
                var siteT = T("Sp01OnSite");
                var site = UnityEngine.Object.FindAnyObjectByType(siteT);
                Assert.IsTrue((bool)Get(siteT, site, "Inside"), "OnSite inside after viewfinder walk-in");
                float targetFov = (float)Get(copyVp.GetType(), copyVp, "fovDeg");
                Assert.AreEqual(targetFov, Camera.main.fieldOfView, 0.5f, "viewfinder FOV must apply");
                var chan2 = UnityEngine.Object.FindAnyObjectByType(chanT);
                Call(chanT, chan2, "HandleActionTap", "ACT_ONSITE");
                yield return WaitFrames(6);
                Assert.IsFalse((bool)Get(rootT, root, "IsOneToOne"), "exit viewfinder must return to sandbox");
                Assert.IsFalse((bool)Get(siteT, site, "Inside"), "exit viewfinder must clear Inside");

                // 锁定主体拒绝删除；未锁临时道具删除 + 腕表一键撤销恢复
                var umb = FindWorldItemBySource("umbrella");
                Assert.IsNotNull(umb, "seeded umbrella missing");
                Assert.IsTrue((bool)Call(pointerT, pointer, "BeginAt", umb.gameObject), "select umbrella failed");
                yield return null;
                Call(pointerT, pointer, "CancelDrag");
                yield return WaitFrames(2);
                string refuse = (string)Call(shellT, null, "Route", "ACT_V5_DELETE");
                yield return null;
                Assert.IsTrue(refuse.Contains("锁定") && refuse.Contains("拒绝"), "locked subject delete must be refused: " + refuse);
                Assert.IsTrue(umb.gameObject.activeInHierarchy, "locked umbrella must stay active");
                Call(shellT, null, "Route", "ACT_V5_INSP_CLOSE");
                yield return null;

                Assert.IsTrue((bool)Call(pointerT, pointer, "BeginAt", copyVp.gameObject), "select copied viewpoint failed");
                yield return null;
                Call(pointerT, pointer, "CancelDrag");
                yield return WaitFrames(2);
                string delVp = (string)Call(shellT, null, "Route", "ACT_V5_DELETE");
                yield return WaitFrames(2);
                Assert.IsTrue(delVp.Contains("删除") && !delVp.Contains("拒绝"), "temporary viewpoint delete failed: " + delVp);
                Assert.IsFalse(copyVp.gameObject.activeInHierarchy, "copied viewpoint must deactivate after delete");
                string wristUndo = (string)Call(shellT, null, "Route", "ACT_V5_W_UNDO");
                yield return WaitFrames(3);
                Assert.IsTrue(wristUndo.Contains("撤销"), "wrist undo note: " + wristUndo);
                Assert.IsTrue(copyVp != null && copyVp.gameObject.activeInHierarchy, "wrist undo must restore deleted viewpoint");

                // 腕表不再重复底部高频条的「磁吸」「撤销」，只保留高价值动作。
                var wristRoot = (Transform)Get(wristT, wrist, "WristRoot");
                Assert.IsNotNull(wristRoot, "wrist root missing");
                Assert.IsNull(wristRoot.Find("Btn_Snap"), "wrist must not duplicate magnetic snap button");
                Assert.IsNull(wristRoot.Find("Btn_Undo"), "wrist must not duplicate undo button");
                string wristTexts = string.Join(" | ", CollectTexts(wristRoot));
                Assert.IsFalse(wristTexts.Contains("磁吸"), "wrist copy must not mention 磁吸: " + wristTexts);
                Assert.IsFalse(wristTexts.Contains("撤销"), "wrist copy must not mention 撤销: " + wristTexts);
                Assert.IsTrue(wristTexts.Contains("空间画布") && wristTexts.Contains("1:1 片场") && wristTexts.Contains("AI 设想片场") && wristTexts.Contains("返回首页"), "wrist high-value actions visible: " + wristTexts);
            }
            finally { LogAssert.ignoreFailingMessages = prevLog; }
        }

        static IEnumerable<string> CollectTexts(Transform root)
        {
            if (root == null) yield break;
            foreach (var tmp in root.GetComponentsInChildren<TMP_Text>(true))
                if (tmp != null && !string.IsNullOrWhiteSpace(tmp.text)) yield return tmp.text;
        }

        static string FindNodeIdByTitle(object graph, string title)
        {
            var nodes = Get(graph.GetType(), graph, "nodes") as System.Collections.IList;
            if (nodes == null) return "";
            for (int i = 0; i < nodes.Count; i++)
                if ((Get(nodes[i].GetType(), nodes[i], "title") as string) == title)
                    return Get(nodes[i].GetType(), nodes[i], "id") as string;
            return "";
        }

        static Component FindWorldItemBySource(string source)
        {
            var t = T("Sp01WorldItem");
            var all = UnityEngine.Object.FindObjectsByType(t, FindObjectsInactive.Exclude);
            for (int i = 0; i < all.Length; i++)
            {
                var comp = all[i] as Component;
                if (comp == null) continue;
                if ((Get(t, comp, "Source") as string) == source) return comp;
            }
            return null;
        }
    }
}
