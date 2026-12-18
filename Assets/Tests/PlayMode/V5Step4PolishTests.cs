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
    public sealed class V5Step4PolishTests
    {
        const string OutDir = @"F:\pico\05_验证记录\2026-12\20261218_v5_rework";
        string _createdProject;
        object _priorOfflineChoice;
        bool _restoredChoice;
        string _priorMode = "Beginner";
        object _priorStorageOverride;
        bool _restoredStorage;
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

        static IEnumerator Click(string commandId)
        {
            var chanT = T("Sp01SpatialChannel");
            var chunk = UnityEngine.Object.FindAnyObjectByType(chanT);
            Assert.IsNotNull(chunk, "SpatialChannel missing");
            Call(chanT, chunk, "HandleActionTap", commandId);
            yield return null;
        }

        /// <summary>按 16:9 验收视口投影（batchmode 默认 GameView 比例可能不是 16:9，截图统一 1920×1080）。</summary>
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

        static bool PickRay(Camera cam, Component expected, out Component hit)
        {
            hit = null;
            if (cam == null || expected == null) return false;
            var bc = expected.GetComponent<BoxCollider>();
            if (bc == null) bc = expected.GetComponentInChildren<BoxCollider>(true);
            if (bc == null) return false;
            Vector3 world = bc.transform.TransformPoint(bc.center);
            Vector2 screen = cam.WorldToScreenPoint(world);
            Ray ray = cam.ScreenPointToRay(screen);
            var ptrT = T("Sp01PointerInput");
            var mi = ptrT.GetMethod("PickThroughGlass", BindingFlags.Public | BindingFlags.Static, null,
                new[] { typeof(Ray), typeof(float) }, null);
            if (mi == null) return false;
            hit = mi.Invoke(null, new object[] { ray, 100f }) as Component;
            return hit != null && ReferenceEquals(hit, expected);
        }

        /// <summary>真实用户入口：从相机向按钮 BoxCollider 中心发射物理射线，确认无遮挡后经 TryBegin 触发业务。</summary>
        static IEnumerator RealClick(string pieceId)
        {
            var cam = Camera.main;
            Assert.IsNotNull(cam, "Camera.main missing");
            var pieceT = T("Sp01Piece");
            var piece = FindPiece(pieceId);
            Assert.IsNotNull(piece, "可见按钮热区不存在: " + pieceId);
            Assert.IsTrue(piece.gameObject.activeInHierarchy, "按钮未激活: " + pieceId);
            var bc = piece.GetComponent<BoxCollider>();
            if (bc == null) bc = piece.GetComponentInChildren<BoxCollider>(true);
            Assert.IsNotNull(bc, "按钮缺少 BoxCollider: " + pieceId);
            Assert.IsTrue(bc.enabled, "按钮 BoxCollider 被禁用: " + pieceId);
            Vector3 world = bc.transform.TransformPoint(bc.center);
            Assert.IsTrue(Viewport169(cam, world, out var vp), "按钮不在视野前方: " + pieceId);
            Assert.IsTrue(vp.x >= 0f && vp.x <= 1f && vp.y >= 0f && vp.y <= 1f,
                "按钮超出 16:9 视口: " + pieceId + " vp=" + vp);
            Assert.IsTrue(PickRay(cam, piece, out var hit),
                "按钮热区被遮挡或物理射线打不中: " + pieceId + " 实际命中=" + (hit != null ? Get(pieceT, hit, "pieceId") as string : "null"));
            Vector3 sp = cam.WorldToScreenPoint(world);
            var screen = new Vector2(sp.x, sp.y);
            var chanT = T("Sp01SpatialChannel");
            var ch = UnityEngine.Object.FindAnyObjectByType(chanT);
            Assert.IsNotNull(ch, "SpatialChannel missing");
            string before = Get(chanT, ch, "LastFeedback") as string;
            var pointerT = T("Sp01PointerInput");
            var pointer = UnityEngine.Object.FindAnyObjectByType(pointerT);
            Assert.IsNotNull(pointer, "pointer missing");
            Call(pointerT, pointer, "TryBegin", screen);
            yield return null;
            string after = Get(chanT, ch, "LastFeedback") as string;
            Assert.AreNotEqual(before, after, "真实点击未触发业务响应: " + pieceId);
        }

        /// <summary>全可见按钮逐颗体检：每个 ACT_V5_* 热区都必须有启用 BoxCollider、在视口内且射线命中自身（无遮挡）。</summary>
        static int AuditVisibleV5ButtonsClickable(string state)
        {
            var cam = Camera.main;
            Assert.IsNotNull(cam, "Camera.main missing");
            var pieceT = T("Sp01Piece");
            int count = 0;
            foreach (var o in UnityEngine.Object.FindObjectsByType(pieceT, FindObjectsInactive.Exclude))
            {
                var comp = o as Component;
                if (comp == null) continue;
                string id = Get(pieceT, comp, "pieceId") as string;
                if (string.IsNullOrEmpty(id) || !id.StartsWith("ACT_V5_", StringComparison.Ordinal)) continue;
                Assert.IsTrue(comp.gameObject.activeInHierarchy, state + " 激活列表混入未激活按钮: " + id);
                var bc = comp.GetComponent<BoxCollider>();
                if (bc == null) bc = comp.GetComponentInChildren<BoxCollider>(true);
                Assert.IsNotNull(bc, state + " 按钮缺少 BoxCollider: " + id);
                Assert.IsTrue(bc.enabled, state + " 按钮 BoxCollider 被禁用: " + id);
                Vector3 world = bc.transform.TransformPoint(bc.center);
                Assert.IsTrue(Viewport169(cam, world, out var vp), state + " 按钮不在视野前方: " + id);
                Assert.IsTrue(vp.x >= -0.01f && vp.x <= 1.01f && vp.y >= -0.01f && vp.y <= 1.01f,
                    state + " 按钮超出 16:9 视口: " + id + " vp=" + vp);
                Assert.IsTrue(PickRay(cam, comp, out var hit),
                    state + " 按钮被遮挡或射线打不中: " + id + " 命中=" + (hit != null ? Get(pieceT, hit, "pieceId") as string : "null"));
                count++;
            }
            Assert.Greater(count, 0, state + " 未发现可点击 V5 按钮");
            return count;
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
            Debug.Log("[V5STEP4] capture " + path);
        }

        static Transform FindRoot(string name)
        {
            var go = GameObject.Find(name);
            return go != null ? go.transform : null;
        }

        static bool IsUnderAny(Transform t, List<Transform> roots)
        {
            for (var cur = t; cur != null; cur = cur.parent)
                for (int i = 0; i < roots.Count; i++)
                    if (roots[i] != null && cur == roots[i]) return true;
            return false;
        }

        static List<string> ActiveV5Texts()
        {
            var roots = new List<Transform>();
            foreach (var name in new[]
                     {
                         "[V5ProductExperience]", "[V5SpatialCanvasArc]", "[V5ObjectInspectorCard]",
                         "[V5TimelineAutoCutPanel]", "[V5TargetedRetakeFlow]", "[V5WristMenuAndViewpoint]",
                         "[V5EntryBar]", "[V5ModelConfigPanel]"
                     })
            {
                var r = FindRoot(name);
                if (r != null) roots.Add(r);
            }
            var vpT = PlayModeTestHelpers.FindTypeByName("V5ViewpointCamera");
            if (vpT != null)
            {
                var vps = UnityEngine.Object.FindObjectsByType(vpT, FindObjectsInactive.Exclude);
                for (int i = 0; i < vps.Length; i++)
                {
                    var c = vps[i] as Component;
                    if (c == null) continue;
                    var tag = Get(vpT, c, "Tag") as Transform;
                    if (tag != null) roots.Add(tag);
                }
            }
            var texts = new List<string>();
            foreach (var tmp in UnityEngine.Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Exclude))
            {
                if (tmp == null || !tmp.enabled || string.IsNullOrWhiteSpace(tmp.text)) continue;
                if (!IsUnderAny(tmp.transform, roots)) continue;
                texts.Add(tmp.text);
            }
            return texts;
        }

        static void AuditNoForbiddenPhoneTerms()
        {
            string[] banned = { "FOV", "Yaw", "Pitch", "Keyframe", "Harness" };
            foreach (var text in ActiveV5Texts())
            {
                for (int i = 0; i < banned.Length; i++)
                    Assert.IsFalse(text.IndexOf(banned[i], StringComparison.OrdinalIgnoreCase) >= 0,
                        "新手模式可见文案出现复杂工程词 '" + banned[i] + "'：" + text);
            }
        }

        static void AuditNoTextOverflow()
        {
            var roots = new List<Transform>();
            foreach (var name in new[]
                     {
                         "[V5ProductExperience]", "[V5SpatialCanvasArc]", "[V5ObjectInspectorCard]",
                         "[V5TimelineAutoCutPanel]", "[V5TargetedRetakeFlow]", "[V5WristMenuAndViewpoint]",
                         "[V5ModelConfigPanel]"
                     })
            {
                var r = FindRoot(name);
                if (r != null) roots.Add(r);
            }
            foreach (var tmp in UnityEngine.Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Exclude))
            {
                if (tmp == null || !tmp.enabled || string.IsNullOrWhiteSpace(tmp.text)) continue;
                if (!IsUnderAny(tmp.transform, roots)) continue;
                Assert.IsFalse(tmp.isTextOverflowing, "V5 文案溢出：" + tmp.text + " @ " + tmp.transform.parent?.name);
            }
        }

        static void AuditHotZonesAndOverlap(params string[] rootNames)
        {
            var polys = new List<(string name, Vector2[] poly)>();
            var cam = Camera.main;
            var pieceT = T("Sp01Piece");
            foreach (var rootName in rootNames)
            {
                var root = FindRoot(rootName);
                if (root == null || !root.gameObject.activeInHierarchy) continue;
                foreach (var bc in root.GetComponentsInChildren<BoxCollider>(false))
                {
                    if (bc == null || !bc.enabled) continue;
                    var piece = bc.GetComponentInParent(pieceT) as Component;
                    string id = piece != null ? Get(pieceT, piece, "pieceId") as string : "";
                    if (id.StartsWith("ACT_V5_HF_") || id.StartsWith("ACT_V5_PH_") || id.StartsWith("ACT_V5_W_"))
                    {
                        var face = bc.transform.Find("Face");
                        if (face != null)
                        {
                            Vector3 fs = face.localScale;
                            if (fs.x > 0.01f && fs.y > 0.01f)
                            {
                                Assert.GreaterOrEqual(bc.size.x / fs.x, 1.049f, "热区宽度需 >= 视觉 105%: " + id);
                                Assert.GreaterOrEqual(bc.size.y / fs.y, 1.049f, "热区高度需 >= 视觉 105%: " + id);
                            }
                        }
                    }
                    if (TryViewportQuad(cam, bc, out var poly)) polys.Add((id + "@" + rootName, poly));
                }
            }
            for (int i = 0; i < polys.Count; i++)
                for (int j = i + 1; j < polys.Count; j++)
                {
                    float area = PolygonOverlapArea(polys[i].poly, polys[j].poly);
                    Assert.Less(area, 0.0008f, "高频/中频按钮热区重叠: " + polys[i].name + " vs " + polys[j].name + " area=" + area.ToString("F4"));
                }
        }

        static void AuditNoV5LineRenderer()
        {
            foreach (var rootName in new[]
                     {
                         "[V5ProductExperience]", "[V5SpatialCanvasArc]", "[V5ObjectInspectorCard]",
                         "[V5TimelineAutoCutPanel]", "[V5TargetedRetakeFlow]", "[V5WristMenuAndViewpoint]",
                         "[V5ModelConfigPanel]"
                     })
            {
                var root = FindRoot(rootName);
                if (root == null) continue;
                Assert.AreEqual(0, root.GetComponentsInChildren<LineRenderer>(true).Length,
                    "V5 不得使用 SpatialAdapter 6.3 不支持的 LineRenderer：" + rootName);
            }
        }

        static Transform FindCardFace(string rootName)
        {
            var root = FindRoot(rootName);
            if (root == null) return null;
            var card = root.Find("Card");
            if (card == null) card = root.Find("WristCard");
            if (card == null) card = root;
            var face = card.Find("Face");
            return face != null ? face : null;
        }

        static bool TryFaceQuad(Camera cam, Transform face, out Vector2[] poly)
        {
            poly = null;
            if (cam == null || face == null) return false;
            var pts = new Vector2[4];
            for (int i = 0; i < 4; i++)
            {
                Vector3 local = new Vector3((i & 1) == 0 ? -0.5f : 0.5f, (i & 2) == 0 ? -0.5f : 0.5f, 0f);
                if (!Viewport169(cam, face.TransformPoint(local), out var vp)) return false;
                pts[i] = vp;
            }
            Vector2 center = (pts[0] + pts[1] + pts[2] + pts[3]) * 0.25f;
            Array.Sort(pts, (a, b) => Mathf.Atan2(a.y - center.y, a.x - center.x).CompareTo(Mathf.Atan2(b.y - center.y, b.x - center.x)));
            poly = pts;
            return true;
        }

        static bool PointInPoly(Vector2 p, Vector2[] poly)
        {
            if (poly == null || poly.Length < 3) return false;
            bool inside = false;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
            {
                if (((poly[i].y > p.y) != (poly[j].y > p.y))
                    && (p.x < (poly[j].x - poly[i].x) * (p.y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x))
                    inside = !inside;
            }
            return inside;
        }

        static void AuditLeftCardDoesNotCoverSandbox(string rootName, string label)
        {
            var cam = Camera.main;
            var face = FindCardFace(rootName);
            Assert.IsNotNull(face, label + " card face missing");
            Assert.IsTrue(TryFaceQuad(cam, face, out var cardPoly), label + " card not in view");
            float maxX = 0f;
            for (int i = 0; i < cardPoly.Length; i++) maxX = Mathf.Max(maxX, cardPoly[i].x);
            Assert.LessOrEqual(maxX, 0.32f, label + " card must stay out of left-half sandbox, maxX=" + maxX.ToString("F3"));
            var vpT = PlayModeTestHelpers.FindTypeByName("V5ViewpointCamera");
            Assert.IsNotNull(vpT, "V5ViewpointCamera type missing");
            var vps = UnityEngine.Object.FindObjectsByType(vpT, FindObjectsInactive.Exclude);
            Component vpA = null;
            for (int i = 0; i < vps.Length; i++)
            {
                var c = vps[i] as Component;
                if (c != null && (Get(vpT, c, "cameraId") as string) == "A") { vpA = c; break; }
            }
            Assert.IsNotNull(vpA, "Viewpoint A missing");
            Assert.IsTrue(Viewport169(cam, vpA.transform.position + Vector3.up * 0.06f, out var p), "Viewpoint A not in view");
            Assert.IsFalse(PointInPoly(p, cardPoly),
                label + " card must not cover Viewpoint A camera");
        }

        static void AuditCardFaceClearOfShutter(string rootName)
        {
            var cam = Camera.main;
            var face = FindCardFace(rootName);
            Assert.IsNotNull(face, rootName + " card face missing");
            Assert.IsTrue(TryFaceQuad(cam, face, out var cardPoly), rootName + " card not in view");
            var shutter = FindPiece("ACT_V5_HF_REC");
            Assert.IsNotNull(shutter, "shutter missing");
            var bc = shutter.GetComponent<BoxCollider>();
            Assert.IsNotNull(bc, "shutter collider missing");
            Assert.IsTrue(TryViewportQuad(cam, bc, out var shutterPoly), "shutter not in view");
            float area = PolygonOverlapArea(cardPoly, shutterPoly);
            Assert.Less(area, 0.0008f, rootName + " card must not cover red shutter, area=" + area.ToString("F4"));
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
            Vector2 center = (pts[0] + pts[1] + pts[2] + pts[3]) * 0.25f;
            Array.Sort(pts, (a, b) => Mathf.Atan2(a.y - center.y, a.x - center.x).CompareTo(Mathf.Atan2(b.y - center.y, b.x - center.x)));
            poly = pts;
            return true;
        }

        static float PolygonOverlapArea(Vector2[] subject, Vector2[] clip)
        {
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

        static int CountActive(Type t)
        {
            return UnityEngine.Object.FindObjectsByType(t, FindObjectsInactive.Exclude).Length;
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
            string dir = Path.Combine(Path.GetTempPath(), "shotfield_v5_step4_modelcfg");
            Directory.CreateDirectory(dir);
            var slotsT = PlayModeTestHelpers.FindTypeByName("V5ModelSlots");
            if (slotsT != null)
            {
                var f = slotsT.GetField("StorageRootOverride", BindingFlags.Public | BindingFlags.Static);
                if (f != null)
                {
                    _priorStorageOverride = f.GetValue(null);
                    f.SetValue(null, dir);
                    _restoredStorage = true;
                    Call(slotsT, null, "ResetCache");
                }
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
                var slotsT = PlayModeTestHelpers.FindTypeByName("V5ModelSlots");
                if (_restoredStorage && slotsT != null)
                {
                    var f = slotsT.GetField("StorageRootOverride", BindingFlags.Public | BindingFlags.Static);
                    f?.SetValue(null, _priorStorageOverride);
                    Call(slotsT, null, "ResetCache");
                    _restoredStorage = false;
                }
                var expT = PlayModeTestHelpers.FindTypeByName("V5ProductExperience");
                var uxT = PlayModeTestHelpers.FindTypeByName("V5UxMode");
                if (expT != null && uxT != null)
                {
                    var exp = UnityEngine.Object.FindAnyObjectByType(expT);
                    if (exp != null)
                    {
                        object mode = Enum.Parse(uxT, _priorMode);
                        Call(expT, exp, "SetMode", mode);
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
        public IEnumerator Step4_DualMode_ModelSlots_UIHotZones_AllPass()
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
            Assert.IsNotNull(exp, "V5ProductExperience missing");
            var uxT = T("V5UxMode");
            var beginner = Enum.Parse(uxT, "Beginner");
            var pro = Enum.Parse(uxT, "Pro");
            _priorMode = Get(expT, null, "CurrentMode").ToString();
            Call(expT, exp, "SetMode", beginner);
            yield return WaitFrames(3);
            Assert.AreEqual("Beginner", Get(expT, exp, "Mode").ToString(), "must start in phone mode");
            Assert.IsTrue(((Transform)Get(expT, exp, "PhoneRoot")).gameObject.activeInHierarchy, "phone panel active");
            Assert.IsFalse(((Transform)Get(expT, exp, "ProRoot")).gameObject.activeInHierarchy, "pro panel hidden in phone mode");
            Assert.IsTrue(((Transform)Get(expT, exp, "HighFreqRoot")).gameObject.activeInHierarchy, "high frequency bar active");
            Assert.IsTrue(((Transform)Get(expT, exp, "ShutterRoot")).gameObject.activeInHierarchy, "round shutter active");
            var canvasT = T("V5SpatialCanvasArc");
            var canvas = Get(shellT, shell, "Canvas");
            var panelT = T("V5TimelineAutoCutPanel");
            var panel = Get(shellT, shell, "TimelinePanel");
            var retakeT = T("V5TargetedRetakeFlow");
            var retake = Get(shellT, shell, "RetakeFlow");
            var kernelT = T("V5HarnessKernel");
            var kernel = Get(kernelT, null, "Shared");
            string proj = (string)Call(shellT, shell, "ActiveProjectId");

            // 生成画布/主体/时间线：画布是独占聚焦浮层，打开时自动收起左卡/腕表/高频条/侧翼
            yield return RealClick("ACT_V5_W_AI");
            yield return WaitFrames(6);
            Assert.IsTrue((bool)Get(canvasT, canvas, "IsOpen"), "AI 设想片场 opens canvas");
            var wing = (Transform)Get(expT, exp, "CanvasWingRoot");
            Assert.IsTrue(wing == null || !wing.gameObject.activeInHierarchy, "canvas wing auto-collapses while canvas overlay open");
            Assert.IsFalse(((Transform)Get(expT, exp, "HighFreqRoot")).gameObject.activeInHierarchy, "high-freq bar hidden under canvas overlay");
            Assert.IsFalse(((Transform)Get(expT, exp, "PhoneRoot")).gameObject.activeInHierarchy, "phone card hidden under canvas overlay");
            var wristT = T("V5WristMenuAndViewpoint");
            var wrist = Get(shellT, shell, "Wrist");
            var wristRoot = (Transform)Get(wristT, wrist, "WristRoot");
            Assert.IsTrue(wristRoot == null || !wristRoot.gameObject.activeInHierarchy, "wrist menu hidden under canvas overlay");
            Assert.IsNotNull(FindPiece("ACT_V5_CANVAS"), "canvas own close button exists");
            Assert.IsNotNull(FindPiece("ACT_V5_CW_RETAKE"), "canvas own retake button exists");
            AuditVisibleV5ButtonsClickable("画布浮层");

            // 选中沙盘参数体 → 属性卡弹出；点空白 → 属性卡收起；再收画布进入手机极简主视图
            var entT = T("V5ParametricEntity");
            var stageEnt = UnityEngine.Object.FindAnyObjectByType(entT) as Component;
            Assert.IsNotNull(stageEnt, "parametric stage entity missing");
            var pointerT = T("Sp01PointerInput");
            var pointer = UnityEngine.Object.FindAnyObjectByType(pointerT);
            Assert.IsNotNull(pointer, "pointer missing");
            Assert.IsTrue((bool)Call(pointerT, pointer, "BeginAt", stageEnt.gameObject), "select parametric entity");
            yield return null;
            Call(pointerT, pointer, "CancelDrag");
            yield return WaitFrames(3);
            var inspT = T("V5ObjectInspectorCard");
            var insp = Get(shellT, shell, "Inspector");
            Assert.IsTrue((bool)Get(inspT, insp, "Visible"), "inspector opens on selected object");
            Assert.IsFalse(wing.gameObject.activeInHierarchy, "wing stays collapsed under overlay");
            Call(pointerT, pointer, "TryBegin", new Vector2(6f, 1074f));
            yield return WaitFrames(3);
            Assert.IsFalse((bool)Get(inspT, insp, "Visible"), "blank click closes inspector");
            Assert.IsFalse(wing.gameObject.activeInHierarchy, "wing remains collapsed while canvas open");

            if ((bool)Get(canvasT, canvas, "IsOpen")) { yield return RealClick("ACT_V5_CANVAS"); yield return WaitFrames(4); }
            Assert.IsFalse((bool)Get(canvasT, canvas, "IsOpen"), "canvas closed for phone minimal view");
            Assert.IsTrue(((Transform)Get(expT, exp, "HighFreqRoot")).gameObject.activeInHierarchy, "workspace restores high-freq bar after overlay closes");
            Assert.IsTrue(((Transform)Get(expT, exp, "PhoneRoot")).gameObject.activeInHierarchy, "workspace restores phone card after overlay closes");
            Assert.IsTrue(wristRoot.gameObject.activeInHierarchy, "workspace restores wrist menu after overlay closes");

            // 1) 手机傻瓜模式交互：氛围、跟拍、AI 帮我剪、帮我改这一镜
            yield return RealClick("ACT_V5_PH_MOOD_0");
            yield return WaitFrames(2);
            Assert.AreEqual("Rain", Get(expT, exp, "Mood") as string, "mood Rain applied");
            Color ambRain = RenderSettings.ambientLight;
            yield return RealClick("ACT_V5_PH_MOOD_1");
            yield return WaitFrames(2);
            Assert.AreEqual("Warm", Get(expT, exp, "Mood") as string, "mood Warm applied");
            Assert.AreNotEqual(ambRain, RenderSettings.ambientLight, "mood must change lighting/ambient");
            yield return RealClick("ACT_V5_PH_MOOD_0");
            yield return WaitFrames(2);

            yield return RealClick("ACT_V5_PH_FOLLOW");
            yield return WaitFrames(2);
            Assert.IsTrue((bool)Get(expT, exp, "FollowingLead"), "follow lead on");
            Assert.IsTrue((Get(expT, exp, "LastNote") as string).Contains("跟拍"), "follow note");
            yield return RealClick("ACT_V5_PH_FOLLOW");
            yield return WaitFrames(2);
            Assert.IsFalse((bool)Get(expT, exp, "FollowingLead"), "follow lead off");
            yield return RealClick("ACT_V5_PH_FOLLOW");
            yield return WaitFrames(2);

            yield return RealClick("ACT_V5_PH_AICUT");
            yield return WaitFrames(6);
            Assert.IsTrue((bool)Get(panelT, panel, "IsOpen"), "AI 粗剪 opens timeline");
            Assert.GreaterOrEqual((int)Get(panelT, panel, "ClipCount"), 2, "phone AI cut clips");
            Assert.IsFalse(((Transform)Get(expT, exp, "HighFreqRoot")).gameObject.activeInHierarchy, "timeline modal hides high-freq bar");
            Assert.IsFalse(((Transform)Get(expT, exp, "PhoneRoot")).gameObject.activeInHierarchy, "timeline modal hides phone card");
            Assert.IsFalse(wristRoot.gameObject.activeInHierarchy, "timeline modal hides wrist menu");
            AuditVisibleV5ButtonsClickable("时间轴浮层");
            yield return RealClick("ACT_V5_TL_CLOSE");
            yield return WaitFrames(4);
            Assert.IsTrue(((Transform)Get(expT, exp, "HighFreqRoot")).gameObject.activeInHierarchy, "high-freq bar returns after timeline closes");
            Assert.IsTrue(((Transform)Get(expT, exp, "PhoneRoot")).gameObject.activeInHierarchy, "phone card returns after timeline closes");

            yield return RealClick("ACT_V5_PH_RETAKE");
            yield return WaitFrames(3);
            Assert.IsTrue((bool)Get(retakeT, retake, "IsOpen"), "AI 帮我调这镜 opens retake ticket");
            Assert.IsFalse(((Transform)Get(expT, exp, "HighFreqRoot")).gameObject.activeInHierarchy, "retake modal hides high-freq bar");
            Assert.IsFalse(((Transform)Get(expT, exp, "PhoneRoot")).gameObject.activeInHierarchy, "retake modal hides phone card");
            Assert.IsFalse(wristRoot.gameObject.activeInHierarchy, "retake modal hides wrist menu");
            AuditVisibleV5ButtonsClickable("定点重拍浮层");
            yield return RealClick("ACT_V5_RT_CLOSE");
            yield return WaitFrames(4);
            Assert.AreEqual("就绪 · 选演员或点“拍”开始录制", Get(shellT, shell, "LastNote") as string, "retake close shows next-step status");
            Assert.IsTrue(((Transform)Get(expT, exp, "HighFreqRoot")).gameObject.activeInHierarchy, "high-freq bar returns after retake closes");
            Assert.IsTrue(((Transform)Get(expT, exp, "PhoneRoot")).gameObject.activeInHierarchy, "phone card returns after retake closes");

            // 新手模式术语检查 + 高频热区/不重叠体检 + 文案不溢出
            AuditNoForbiddenPhoneTerms();
            AuditNoTextOverflow();
            AuditHotZonesAndOverlap("[V5HighFreqBar]", "[V5PhonePanel]", "[V5WristMenuAndViewpoint]");
            AuditNoV5LineRenderer();
            AuditLeftCardDoesNotCoverSandbox("[V5PhonePanel]", "Phone");
            AuditCardFaceClearOfShutter("[V5WristMenuAndViewpoint]");
            AuditCardFaceClearOfShutter("[V5PhonePanel]");
            AuditVisibleV5ButtonsClickable("手机新手常态");
            yield return WaitFrames(3);
            yield return Capture("20261218_V5Step5_06_手机新手常态.png");

            // 记录进度快照，验证切换不丢进度
            int nodesBefore = (int)Get(canvasT, canvas, "NodeCount");
            var itemT = T("Sp01WorldItem");
            int itemsBefore = CountActive(itemT);
            var tlBefore = Get(panelT, panel, "Timeline");
            var vtBefore = Get(tlBefore.GetType(), tlBefore, "VideoTrack");
            var clipsBefore = Get(vtBefore.GetType(), vtBefore, "clips") as System.Collections.IList;
            int clipCountBefore = clipsBefore.Count;
            float clip0DurBefore = (float)Get(clipsBefore[0].GetType(), clipsBefore[0], "duration");

            // 2) 顶部低频层：切专业模式，验证同一工程/镜头数据不丢
            yield return RealClick("ACT_V5_TOP");
            yield return WaitFrames(3);
            Assert.IsTrue((bool)Get(expT, exp, "IsTopExpanded"), "settings center opens");
            Assert.IsFalse(((Transform)Get(expT, exp, "HighFreqRoot")).gameObject.activeInHierarchy, "settings modal hides high-freq bar");
            Assert.IsFalse(((Transform)Get(expT, exp, "PhoneRoot")).gameObject.activeInHierarchy, "settings modal hides phone card");
            Assert.IsFalse(wristRoot.gameObject.activeInHierarchy, "settings modal hides wrist menu");
            Call(shellT, null, "Route", "ACT_V5_SET_TAB_CONTROL");
            yield return WaitFrames(2);
            yield return RealClick("ACT_V5_SET_MODE_1");
            yield return WaitFrames(4);
            Assert.AreEqual("Pro", Get(expT, exp, "Mode").ToString(), "switch to Pro");
            Assert.IsFalse((bool)Get(expT, exp, "IsTopExpanded"), "mode switch auto-collapses settings");
            Assert.IsTrue(((Transform)Get(expT, exp, "ProRoot")).gameObject.activeInHierarchy, "pro panel active");
            Assert.IsFalse(((Transform)Get(expT, exp, "PhoneRoot")).gameObject.activeInHierarchy, "phone panel hidden in Pro");
            Assert.IsTrue(((Transform)Get(expT, exp, "HighFreqRoot")).gameObject.activeInHierarchy, "high-freq bar returns in Pro");
            Assert.AreEqual(nodesBefore, (int)Get(canvasT, canvas, "NodeCount"), "canvas nodes preserved across mode switch");
            Assert.AreEqual(itemsBefore, CountActive(itemT), "sandbox entities preserved across mode switch");
            Assert.AreEqual(clipCountBefore, ClipCount(panel), "timeline clip count preserved across mode switch");
            Assert.AreEqual(clip0DurBefore, Clip0Duration(panel), 0.0001f, "timeline trim preserved across mode switch");
            Assert.AreEqual("Rain", Get(expT, exp, "Mood") as string, "mood preserved across mode switch");

            // 3) 专业扛机模式：文案/参数/焦段/A-B/高度/锁定/越轴遮挡/大摄影机/护照/精剪
            var proRoot = (Transform)Get(expT, exp, "ProRoot");
            var proTexts = new List<string>();
            foreach (var tmp in proRoot.GetComponentsInChildren<TMP_Text>(false))
                if (tmp != null && !string.IsNullOrWhiteSpace(tmp.text)) proTexts.Add(tmp.text);
            string joined = string.Join(" | ", proTexts);
            Assert.IsTrue(joined.Contains("24mm") && joined.Contains("85mm"), "pro focal chips visible: " + joined);
            Assert.IsTrue(joined.Contains("构图："), "pro verdict hint visible: " + joined);
            Assert.IsFalse(joined.Contains("…"), "pro verdict must not truncate conclusion: " + joined);
            Assert.IsTrue(joined.Contains("高度") && joined.Contains("俯仰") && joined.Contains("平移") && joined.Contains("焦段"), "pro numeric readout visible");
            Assert.IsTrue(joined.Contains("镜头记录单") && joined.Contains("多轨精剪"), "pro shot log/cut visible: " + joined);
            Assert.IsFalse(joined.Contains("护照"), "pro copy avoids jargon 护照: " + joined);
            AuditHotZonesAndOverlap("[V5HighFreqBar]", "[V5ProPanel]", "[V5WristMenuAndViewpoint]");
            AuditLeftCardDoesNotCoverSandbox("[V5ProPanel]", "Pro");
            AuditCardFaceClearOfShutter("[V5WristMenuAndViewpoint]");
            AuditCardFaceClearOfShutter("[V5ProPanel]");
            AuditNoV5LineRenderer();
            AuditVisibleV5ButtonsClickable("专业导演常态");

            yield return RealClick("ACT_V5_PRO_GRAB");
            yield return WaitFrames(3);
            var camItemT = T("Sp01CameraItem");
            Assert.GreaterOrEqual(CountActive(camItemT), 1, "big camera prop spawned/grab-ready");
            Assert.IsTrue((Get(expT, exp, "LastNote") as string).Contains("大摄影机"), "big camera note");

            var rigT = T("Sp01ShotRig");
            var rig = UnityEngine.Object.FindAnyObjectByType(rigT);
            Assert.IsNotNull(rig, "ShotRig missing");
            yield return RealClick("ACT_V5_PRO_FOCAL_24");
            yield return WaitFrames(2);
            var filmCam = Get(rigT, rig, "filmCamera") as Camera;
            Assert.IsNotNull(filmCam, "filmCamera missing");
            float fov24 = filmCam.fieldOfView;
            Assert.Greater(fov24, 62f, "24mm focal should widen fov to ~73°: " + fov24);
            yield return RealClick("ACT_V5_PRO_FOCAL_85");
            yield return WaitFrames(2);
            float fov85 = filmCam.fieldOfView;
            Assert.Less(fov85, fov24 - 20f, "85mm focal should narrow fov");
            yield return RealClick("ACT_V5_PRO_FOCAL_50");
            yield return WaitFrames(2);
            string activeCam = (string)Get(rigT, rig, "ActiveCamera");
            string otherCam = activeCam == "A" ? "B" : "A";
            yield return RealClick(otherCam == "A" ? "ACT_V5_PRO_CAM_A" : "ACT_V5_PRO_CAM_B");
            yield return WaitFrames(2);
            Assert.AreEqual(otherCam, (string)Get(rigT, rig, "ActiveCamera") as string, "pro A/B camera switch");
            yield return RealClick(activeCam == "A" ? "ACT_V5_PRO_CAM_A" : "ACT_V5_PRO_CAM_B");
            yield return WaitFrames(2);

            Vector3 posBefore = filmCam.transform.position;
            yield return RealClick("ACT_V5_PRO_UP");
            yield return WaitFrames(2);
            Assert.Greater(filmCam.transform.position.y, posBefore.y + 0.005f, "pro height adjust works");
            bool freeBefore = (bool)Call(rigT, rig, "IsFreeLook", (string)Get(rigT, rig, "ActiveCamera"));
            yield return RealClick("ACT_V5_PRO_LOCK");
            yield return WaitFrames(2);
            bool freeAfter = (bool)Call(rigT, rig, "IsFreeLook", (string)Get(rigT, rig, "ActiveCamera"));
            Assert.AreNotEqual(freeBefore, freeAfter, "pro subjest lock toggle works");
            yield return RealClick("ACT_V5_PRO_LOCK");
            yield return WaitFrames(2);

            yield return WaitFrames(3);
            AuditNoTextOverflow();
            yield return Capture("20261218_V5Step5_07_专业导演常态.png");

            yield return RealClick("ACT_V5_PRO_PASSPORT");
            yield return WaitFrames(3);
            var deskT = T("Sp01EditDesk");
            var desk = UnityEngine.Object.FindAnyObjectByType(deskT, FindObjectsInactive.Include);
            Assert.IsTrue((bool)Get(deskT, desk, "IsOpen"), "passport opens edit desk");
            Call(deskT, desk, "Handle", "ACT_DESK_CLOSE");
            yield return WaitFrames(3);
            yield return RealClick("ACT_V5_PRO_CUT");
            yield return WaitFrames(3);
            Assert.IsTrue((bool)Get(panelT, panel, "IsOpen"), "pro multi-track cut opens timeline");
            yield return RealClick("ACT_V5_TL_CLOSE");
            yield return WaitFrames(2);

            // 4) 高频条：磁吸、片场、拍/停（录制中隐藏非必要按钮）、回看、撤销
            string snapBefore = Get(shellT, shell, "SnapMode").ToString();
            yield return RealClick("ACT_V5_HF_SNAP");
            yield return WaitFrames(2);
            Assert.AreNotEqual(snapBefore, Get(shellT, shell, "SnapMode").ToString(), "high-freq snap cycles");
            var rootT = T("Sp01Root");
            var root = Get(rootT, null, "Instance");
            yield return RealClick("ACT_V5_HF_SITE");
            yield return WaitFrames(6);
            Assert.IsTrue((bool)Get(rootT, root, "IsOneToOne"), "high-freq enters 1:1");
            yield return RealClick("ACT_V5_HF_SITE");
            yield return WaitFrames(6);
            Assert.IsFalse((bool)Get(rootT, root, "IsOneToOne"), "high-freq returns to sandbox");

            yield return RealClick("ACT_V5_HF_REC");
            yield return WaitFrames(3);
            var railT = T("Sp01ToolRail");
            Assert.IsTrue((bool)Get(railT, null, "Recording"), "big shutter starts recording");
            var reviewPiece = FindPiece("ACT_V5_HF_REVIEW");
            Assert.IsTrue(reviewPiece == null || !reviewPiece.gameObject.activeInHierarchy, "non-essential buttons hidden while recording");
            Assert.IsTrue(((Transform)Get(expT, exp, "ShutterRoot")).gameObject.activeInHierarchy, "shutter remains visible while recording");
            yield return WaitFrames(10);
            yield return RealClick("ACT_V5_HF_REC");
            yield return WaitFrames(4);
            Assert.IsFalse((bool)Get(railT, null, "Recording"), "big shutter stops recording");

            yield return RealClick("ACT_V5_HF_REVIEW");
            yield return WaitFrames(4);
            var sessionT = T("Sp01Session");
            string layout = Get(sessionT, null, "Layout")?.ToString() ?? "";
            Assert.IsTrue(layout == "Review" || (Get(expT, exp, "LastNote") as string).Contains("回看"), "review opens or feedback valid: " + layout);
            yield return Click("ACT_EXITREVIEW");
            yield return WaitFrames(4);

            string undoNote = (string)Call(shellT, null, "Route", "ACT_V5_HF_UNDO");
            yield return WaitFrames(2);
            Assert.IsTrue(undoNote.Contains("撤销"), "high-freq undo works: " + undoNote);

            // 5) 双栏设置中心：模型配置四键、三轨独立绑定、本轨清空、导出多视角
            yield return RealClick("ACT_V5_TOP");
            yield return WaitFrames(2);
            Call(shellT, null, "Route", "ACT_V5_SET_TAB_MODEL");
            yield return WaitFrames(2);
            yield return RealClick("ACT_V5_LF_MODELCFG");
            yield return WaitFrames(3);
            var configT = T("V5ModelConfigPanel");
            var config = Get(expT, exp, "ModelPanel");
            Assert.IsTrue((bool)Get(configT, config, "IsOpen"), "model config panel opens");
            Assert.IsFalse(((Transform)Get(expT, exp, "HighFreqRoot")).gameObject.activeInHierarchy, "model modal hides high-freq bar");
            Assert.IsFalse(((Transform)Get(expT, exp, "ProRoot")).gameObject.activeInHierarchy, "model modal hides pro card");
            Assert.IsFalse(((Transform)Get(expT, exp, "TopRoot")).gameObject.activeInHierarchy, "model modal hides top bar");
            Assert.IsFalse(wristRoot.gameObject.activeInHierarchy, "model modal hides wrist menu");
            AuditVisibleV5ButtonsClickable("模型配置浮层");
            string cfgTexts = string.Join(" | ", CollectTexts((Transform)Get(configT, config, "UiRoot")));
            Assert.IsTrue(cfgTexts.Contains("导演 AI") && cfgTexts.Contains("3D 建模") && cfgTexts.Contains("生图视觉") && cfgTexts.Contains("自定义 AI"), "open 3-track slots visible: " + cfgTexts);
            Assert.IsTrue(cfgTexts.Contains("粘贴 Key") && cfgTexts.Contains("测试连接") && cfgTexts.Contains("清空此轨") && cfgTexts.Contains("完成关闭"), "model config 4 bottom actions visible: " + cfgTexts);
            Assert.IsTrue(cfgTexts.Contains("地址|模型|Key"), "paste format hint visible: " + cfgTexts);
            Assert.IsFalse(cfgTexts.Contains("导出多视角"), "export multi-view removed from model config: " + cfgTexts);
            var slotsT = T("V5ModelSlots");
            yield return RealClick("ACT_V5_MC_TRACK_3d");
            yield return WaitFrames(2);
            string cfg3d = string.Join(" | ", CollectTexts((Transform)Get(configT, config, "UiRoot")));
            Assert.IsTrue(cfg3d.Contains("自定义 3D") && cfg3d.Contains("内置建模"), "3d track separated from llm: " + cfg3d);
            yield return RealClick("ACT_V5_MC_TRACK_llm");
            yield return WaitFrames(2);
            yield return RealClick("ACT_V5_MC_SEL_jimeng");
            yield return WaitFrames(2);
            Assert.AreEqual("jimeng", (string)Get(slotsT, null, "ActiveId"), "jimeng slot selected");
            string fakeKey = "unit-test-secret-do-not-log";
            Call(slotsT, null, "ConfigureSlot", "jimeng", "https://example.invalid/v1/chat/completions", "test-model", fakeKey);
            Call(slotsT, null, "ConfigureSlot", "custom_3d", "https://example.invalid/v1/mesh", "custom-3d-v1", "unit-test-3d-key");
            yield return RealClick("ACT_V5_MC_SEL_jimeng");
            yield return WaitFrames(2);
            string cfgTexts2 = string.Join(" | ", CollectTexts((Transform)Get(configT, config, "UiRoot")));
            Assert.IsTrue(cfgTexts2.Contains("本地已配置"), "configured key status visible without value");
            Assert.IsFalse(cfgTexts2.Contains(fakeKey), "secret key must never appear in UI");
            var jimengSlot = Call(slotsT, null, "Find", "jimeng");
            Assert.IsTrue((bool)Call(slotsT, null, "IsConfigured", jimengSlot), "configured slot status");
            Assert.IsNotNull(Call(slotsT, null, "BuildAdapter"), "configured tool slot builds standard adapter");
            yield return RealClick("ACT_V5_MC_TEST");
            yield return WaitFrames(2);
            Assert.IsTrue((Get(expT, exp, "LastNote") as string).Contains("配置完整"), "test connection reports local validation: " + Get(expT, exp, "LastNote"));
            yield return RealClick("ACT_V5_MC_CLEAR");
            yield return WaitFrames(2);
            Assert.IsTrue((Get(expT, exp, "LastNote") as string).Contains("已清空本轨"), "clear this track feedback: " + Get(expT, exp, "LastNote"));
            Assert.IsFalse((bool)Call(slotsT, null, "HasKey", Call(slotsT, null, "Find", "jimeng")), "clear this track removes llm key");
            Assert.IsTrue((bool)Call(slotsT, null, "HasKey", Call(slotsT, null, "Find", "custom_3d")), "clear this track must not touch 3d track key");
            yield return RealClick("ACT_V5_MC_SEL_offline");
            yield return WaitFrames(2);
            Assert.IsNull(Call(slotsT, null, "BuildAdapter"), "offline slot falls back to rule engine");
            yield return Capture("20261218_V5Step5_08_模型配置弹窗.png");
            yield return RealClick("ACT_V5_MC_CLOSE");
            yield return WaitFrames(4);
            Assert.IsTrue(((Transform)Get(expT, exp, "HighFreqRoot")).gameObject.activeInHierarchy, "high-freq bar returns after model config closes");
            Assert.IsTrue(((Transform)Get(expT, exp, "TopRoot")).gameObject.activeInHierarchy, "top bar returns after model config closes");

            // 导出多视角放到设置中心「AI 与 3D 模型」
            yield return RealClick("ACT_V5_TOP");
            yield return WaitFrames(2);
            Call(shellT, null, "Route", "ACT_V5_SET_TAB_MODEL");
            yield return WaitFrames(2);
            yield return RealClick("ACT_V5_LF_EXPORTREF");
            yield return WaitFrames(4);
            Assert.IsTrue((Get(expT, exp, "LastNote") as string).Contains("导出多视角") && (Get(expT, exp, "LastNote") as string).Contains("已导出"), "viewpoint reference export runs from settings center");
            string refDir = Path.Combine(V5ProjectDir(proj), "v5_reference");
            Assert.IsTrue(File.Exists(Path.Combine(refDir, "reference_manifest.json")), "reference manifest written");
            Assert.GreaterOrEqual(Directory.GetFiles(refDir, "*.png").Length, 1, "multi-view reference png written");
            Call(shellT, null, "Route", "ACT_V5_SET_CLOSE");
            yield return WaitFrames(2);

            // 导出成片 / 联机实验室
            yield return RealClick("ACT_V5_TOP");
            yield return WaitFrames(2);
            Call(shellT, null, "Route", "ACT_V5_SET_TAB_MODEL");
            yield return WaitFrames(2);
            yield return RealClick("ACT_V5_LF_EXPORT");
            yield return WaitFrames(4);
            Assert.IsTrue((Get(expT, exp, "LastNote") as string).Contains("导出成片"), "export chain invoked");
            Call(shellT, null, "Route", "ACT_V5_LF_NETLAB");
            yield return WaitFrames(3);
            Assert.IsTrue((Get(expT, exp, "LastNote") as string).Contains("实验室"), "lab/net entry invoked");
            var labT = T("Sp01LabPanel");
            var lab = UnityEngine.Object.FindAnyObjectByType(labT, FindObjectsInactive.Include);
            if (lab != null && (bool)Get(labT, lab, "IsOpen")) Call(labT, lab, "SetOpen", false);
            yield return WaitFrames(4);

            // 切回新手模式再验证不丢进度
            yield return RealClick("ACT_V5_TOP");
            yield return WaitFrames(2);
            Call(shellT, null, "Route", "ACT_V5_SET_TAB_CONTROL");
            yield return WaitFrames(2);
            yield return RealClick("ACT_V5_SET_MODE_0");
            yield return WaitFrames(4);
            Assert.AreEqual("Beginner", Get(expT, exp, "Mode").ToString(), "switch back to Beginner");
            Assert.IsFalse((bool)Get(expT, exp, "IsTopExpanded"), "mode switch auto-collapses settings again");
            Assert.IsTrue(((Transform)Get(expT, exp, "PhoneRoot")).gameObject.activeInHierarchy, "phone panel back");
            Assert.AreEqual(nodesBefore, (int)Get(canvasT, canvas, "NodeCount"), "canvas preserved after round-trip mode switch");
            Assert.AreEqual(clipCountBefore, ClipCount(panel), "timeline preserved after round-trip mode switch");

            // 删作品：取消不删除；最后确认删除回首页
            Call(shellT, null, "Route", "ACT_V5_LF_REQ_DELPROJ");
            yield return WaitFrames(2);
            Assert.AreEqual("DeleteProject", Get(expT, exp, "PendingConfirm").ToString(), "delete project enters confirm");
            Assert.IsFalse((bool)Get(projectsT, null, "Home"), "not deleted before confirm");
            Call(shellT, null, "Route", "ACT_V5_LF_CANCEL");
            yield return WaitFrames(2);
            Assert.AreEqual("None", Get(expT, exp, "PendingConfirm").ToString(), "delete cancel clears pending");
            Assert.IsFalse((bool)Get(projectsT, null, "Home"), "delete cancel keeps project");
            Call(shellT, null, "Route", "ACT_V5_LF_REQ_DELPROJ");
            yield return WaitFrames(2);
            Call(shellT, null, "Route", "ACT_V5_LF_CONFIRM");
            yield return WaitFrames(8);
            Assert.IsTrue((bool)Get(projectsT, null, "Home"), "confirm delete archives project and returns home");
            _createdProject = null;
            yield return WaitFrames(4);
        }

        [UnityTest]
        public IEnumerator Step5_TopBarEntriesAndWristHome_RealPointerClick_AllPass()
        {
            LogAssert.ignoreFailingMessages = true;
            yield return SceneManager.LoadSceneAsync("Assets/Scenes/SP01_Studio.unity", LoadSceneMode.Single);
            yield return WaitFrames(8);
            var projectsT = T("Sp01Projects");
            var chanT = T("Sp01SpatialChannel");
            var channel = UnityEngine.Object.FindAnyObjectByType(chanT);
            Assert.IsNotNull(channel, "SpatialChannel missing");
            // 第一次作品：实测顶栏 素材库 / 建景提案 / 保存并返回首页 真实点击
            Call(chanT, channel, "HandleActionTap", "ACT_PROJECT_ideabus");
            yield return WaitFrames(4);
            float deadline = Time.realtimeSinceStartup + 20f;
            while ((bool)Get(projectsT, null, "Home") && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.IsFalse((bool)Get(projectsT, null, "Home"), "must leave home");
            string firstProj = Get(projectsT, null, "CurrentId") as string;
            _createdProject = firstProj;
            yield return WaitFrames(8);
            var assetT = T("Sp01AssetPanel");
            var assetPanel = UnityEngine.Object.FindAnyObjectByType(assetT, FindObjectsInactive.Include);
            Assert.IsNotNull(assetPanel, "AssetPanel missing");
            yield return RealClick("ACT_V5_TOP_ASSETS");
            yield return WaitFrames(4);
            Assert.IsTrue((bool)Get(assetT, assetPanel, "Requested"), "top 素材库 must request asset panel");
            Assert.IsNotNull(FindPiece("ACT_PROJECT_assets"), "legacy asset toggle returns for closing");
            yield return RealClick("ACT_PROJECT_assets");
            yield return WaitFrames(4);
            Assert.IsFalse((bool)Get(assetT, assetPanel, "Requested"), "asset panel closes on second real click");
            yield return RealClick("ACT_V5_TOP_PLAN");
            yield return WaitFrames(3);
            var shellT = T("V5StudioShellBridge");
            var shell = UnityEngine.Object.FindAnyObjectByType(shellT);
            string planNote = Get(shellT, shell, "LastNote") as string ?? "";
            Assert.IsFalse(planNote.Contains("失败"), "plan button must give clear feedback: " + planNote);
            yield return RealClick("ACT_V5_TOP_HOME");
            yield return WaitFrames(10);
            Assert.IsTrue((bool)Get(projectsT, null, "Home"), "top 保存并返回首页 returns home");
            if (!string.IsNullOrEmpty(firstProj))
            {
                Call(projectsT, null, "Archive", firstProj);
                _createdProject = null;
            }
            yield return WaitFrames(4);

            // 第二次作品：实测腕表 返回首页 真实点击
            channel = UnityEngine.Object.FindAnyObjectByType(chanT);
            Assert.IsNotNull(channel, "SpatialChannel missing on second cycle");
            Call(chanT, channel, "HandleActionTap", "ACT_PROJECT_ideabus");
            yield return WaitFrames(4);
            deadline = Time.realtimeSinceStartup + 20f;
            while ((bool)Get(projectsT, null, "Home") && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.IsFalse((bool)Get(projectsT, null, "Home"), "second project must open");
            _createdProject = Get(projectsT, null, "CurrentId") as string;
            yield return WaitFrames(8);
            yield return RealClick("ACT_V5_W_HOME");
            yield return WaitFrames(10);
            Assert.IsTrue((bool)Get(projectsT, null, "Home"), "wrist 返回首页 returns home");
        }

        static IEnumerable<string> CollectTexts(Transform root)
        {
            if (root == null) yield break;
            foreach (var tmp in root.GetComponentsInChildren<TMP_Text>(false))
                if (tmp != null && !string.IsNullOrWhiteSpace(tmp.text)) yield return tmp.text;
        }

        static string V5ProjectDir(string proj)
        {
            var vaultT = T("V5SubjectVault");
            return Call(vaultT, null, "ProjectDirectory", proj) as string;
        }

        static int ClipCount(object panel)
        {
            var tl = Get(panel.GetType(), panel, "Timeline");
            if (tl == null) return 0;
            var vt = Get(tl.GetType(), tl, "VideoTrack");
            var clips = Get(vt.GetType(), vt, "clips") as System.Collections.IList;
            return clips != null ? clips.Count : 0;
        }

        static float Clip0Duration(object panel)
        {
            var tl = Get(panel.GetType(), panel, "Timeline");
            if (tl == null) return 0f;
            var vt = Get(tl.GetType(), tl, "VideoTrack");
            var clips = Get(vt.GetType(), vt, "clips") as System.Collections.IList;
            if (clips == null || clips.Count == 0) return 0f;
            return (float)Get(clips[0].GetType(), clips[0], "duration");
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
    }
}
