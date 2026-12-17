// V5 2.5D 环绕弧面空间画布：把 V5CanvasGraph 渲染成环绕在微缩沙盘后上方的轻弧面全景画布。
// 保留 2D 无限画布成熟的左→右阅读与有向血缘连线，同时利用 VR 空间计算：
// 节点卡片绕用户弧面排布、朝向观察者；选中/悬停节点时以金色空间血缘光束连到沙盘里的 3D 实体/机位。
// 布局按类型左→右分列、同列最多两行（4 个以内自动 2×2 排布），并逐节点求解相机视口带内的高度，
// 保证默认沙盘视角下全部卡片完整处于视野上方、不裁切也不压住沙盘。层级 5（拍摄机不进 UI 层）。

using System.Collections.Generic;
using ShotField.RuntimeUI;
using TMPro;
using UnityEngine;

namespace ShotField.SP01.V5
{
    public sealed class V5SpatialCanvasArc : MonoBehaviour
    {
        sealed class NodeView
        {
            public V5CanvasNode node;
            public Transform root;
            public Transform outline;
            public Vector3 worldPos;
            public float xOffset;
            public float yOffset;
        }

        sealed class EdgeView
        {
            public V5CanvasEdge edge;
            public V5SpatialLine line;
            public V5SpatialLine arrow;
            public bool highlighted;
        }

        const float kCardW = 0.34f;
        const float kCardH = 0.16f;
        const float kRowStep = 0.175f;
        const float kColGap = 0.035f;
        const float kGroupGap = 0.085f;
        const float kViewBandY = 0.815f;

        static readonly string[] kKindOrder =
        {
            V5NodeKinds.Idea, V5NodeKinds.Script, V5NodeKinds.Subject,
            V5NodeKinds.Stage, V5NodeKinds.CameraShot, V5NodeKinds.RoughCut
        };

        V5StudioShellBridge m_Shell;
        Transform m_Root;
        Transform m_Backdrop;
        Transform m_BottomBar;
        V5SpatialLine m_Tether;
        readonly List<NodeView> m_Views = new List<NodeView>();
        readonly Dictionary<string, NodeView> m_ById = new Dictionary<string, NodeView>(System.StringComparer.OrdinalIgnoreCase);
        readonly List<EdgeView> m_Edges = new List<EdgeView>();
        readonly List<Transform> m_BackdropPanels = new List<Transform>();
        bool m_Built;
        bool m_Open;
        float m_FlowWidth;
        float m_MaxRows = 1;
        string m_ProjectId = "";
        string m_Selected = "";
        string m_Hovered = "";

        public bool IsOpen => m_Open;
        public string SelectedNodeId => m_Selected;
        public string HoveredNodeId => m_Hovered;
        public string LastNote { get; private set; } = "画布：收起";
        public int NodeCount => m_Views.Count;
        public bool TetherActive => m_Tether != null && m_Tether.gameObject.activeSelf;
        public bool IsBuilt => m_Built;
        public Transform UiRoot => m_Root;

        public void Build(V5StudioShellBridge shell)
        {
            if (m_Built) return;
            m_Shell = shell;
            var rootGo = new GameObject("[V5SpatialCanvasArc]");
            rootGo.transform.SetParent(transform, false);
            m_Root = rootGo.transform;
            m_Backdrop = new GameObject("Backdrop").transform;
            m_Backdrop.SetParent(m_Root, false);
            m_Tether = V5SpatialKit.CreateLine(m_Root, "SpatialTether", V5SpatialKit.Gold, 0.0048f);
            m_Tether.gameObject.SetActive(false);
            // 画布独占时的自有底部操作条：关闭画布与两个高频 AI 动作，不再依赖会撞车的侧翼/腕表/底部高频条。
            m_BottomBar = V5SpatialKit.CreateCard(m_Root, "BottomBar", "", new Vector2(0.40f, 0.062f),
                V5SpatialKit.CardDark, false, SpatialUiKit.CornerControl);
            V5SpatialKit.AddChip(m_BottomBar, "Btn_Close", new Vector3(-0.128f, 0f, 0f), new Vector2(0.12f, 0.044f),
                "收起画布", "ACT_V5_CANVAS");
            V5SpatialKit.AddChip(m_BottomBar, "Btn_Cut", new Vector3(0f, 0f, 0f), new Vector2(0.12f, 0.044f),
                "AI 粗剪", "ACT_V5_CW_CUT");
            V5SpatialKit.AddChip(m_BottomBar, "Btn_Retake", new Vector3(0.128f, 0f, 0f), new Vector2(0.12f, 0.044f),
                "AI 帮我调这镜", "ACT_V5_CW_RETAKE");
            m_Built = true;
            m_Root.gameObject.SetActive(false);
        }

        public void SetOpen(bool open)
        {
            if (!m_Built) return;
            if (open && m_Shell != null) m_Shell.NotifyOverlayOpened("canvas");
            m_Open = open;
            if (m_Root != null) m_Root.gameObject.SetActive(open);
            if (open) RefreshGraph();
            else if (m_Tether != null) m_Tether.gameObject.SetActive(false);
            LastNote = open ? "画布：展开" : "画布：收起";
        }

        public void SetVisible(bool visible)
        {
            if (!m_Built || m_Root == null) return;
            bool want = m_Open && visible;
            if (m_Root.gameObject.activeSelf != want) m_Root.gameObject.SetActive(want);
        }

        public void RefreshGraph()
        {
            if (!m_Built) return;
            var kernel = V5HarnessKernel.Shared;
            m_ProjectId = m_Shell != null ? m_Shell.ActiveProjectId() : kernel.ActiveProjectId();
            var graph = kernel.CanvasFor(m_ProjectId);

            for (int i = 0; i < m_Views.Count; i++)
            {
                var r = m_Views[i].root;
                if (r == null) continue;
                r.gameObject.SetActive(false);
                Destroy(r.gameObject);
            }
            m_Views.Clear();
            m_ById.Clear();
            for (int i = 0; i < m_Edges.Count; i++)
            {
                var ev = m_Edges[i];
                if (ev.line != null) { ev.line.gameObject.SetActive(false); Destroy(ev.line.gameObject); }
                if (ev.arrow != null) { ev.arrow.gameObject.SetActive(false); Destroy(ev.arrow.gameObject); }
            }
            m_Edges.Clear();
            V5SpatialKit.DestroyChildren(m_Backdrop);
            m_BackdropPanels.Clear();
            if (!string.IsNullOrEmpty(m_Selected) && graph.FindNode(m_Selected) == null) m_Selected = "";

            for (int i = 0; i < graph.nodes.Count; i++)
            {
                var node = graph.nodes[i];
                if (node == null) continue;
                var view = CreateView(node);
                m_Views.Add(view);
                m_ById[node.id] = view;
            }
            LayoutSlots();
            for (int i = 0; i < graph.edges.Count; i++)
            {
                var e = graph.edges[i];
                if (e == null || !m_ById.ContainsKey(e.from) || !m_ById.ContainsKey(e.to)) continue;
                var ev = new EdgeView
                {
                    edge = e,
                    line = V5SpatialKit.CreateLine(m_Root, "Edge_" + i, V5SpatialKit.Muted, 0.0033f),
                    arrow = V5SpatialKit.CreateLine(m_Root, "Arrow_" + i, V5SpatialKit.Muted, 0.0033f)
                };
                m_Edges.Add(ev);
            }
            BuildBackdrop();
            LayoutNow();
            V5SpatialKit.EnsureDeviceRegistered(m_Root.gameObject);
        }

        void LayoutSlots()
        {
            // 按类型分列：左→右阅读；同列节点 ≤2 行竖排、>2 个拆成两列（≤4 个 2x2），避免竖向堆叠出画。
            float total = 0f;
            int groups = 0;
            for (int k = 0; k < kKindOrder.Length; k++)
            {
                var list = NodesOfKind(kKindOrder[k]);
                if (list.Count == 0) continue;
                int rows = Mathf.Min(2, list.Count);
                int cols = Mathf.CeilToInt((float)list.Count / rows);
                float w = cols * kCardW + (cols - 1) * kColGap;
                total += w;
                groups++;
                m_MaxRows = Mathf.Max(m_MaxRows, rows);
                for (int col = 0; col < cols; col++)
                {
                    int colCount = Mathf.Min(rows, list.Count - col * rows);
                    for (int r = 0; r < colCount; r++)
                    {
                        var v = list[col * rows + r];
                        v.xOffset = (col - (cols - 1) * 0.5f) * (kCardW + kColGap);
                        v.yOffset = (r - (colCount - 1) * 0.5f) * kRowStep;
                    }
                }
            }
            total += Mathf.Max(0, groups - 1) * kGroupGap;
            m_FlowWidth = total;
            float cursor = -total * 0.5f;
            for (int k = 0; k < kKindOrder.Length; k++)
            {
                var list = NodesOfKind(kKindOrder[k]);
                if (list.Count == 0) continue;
                int rows = Mathf.Min(2, list.Count);
                int cols = Mathf.CeilToInt((float)list.Count / rows);
                float w = cols * kCardW + (cols - 1) * kColGap;
                float center = cursor + w * 0.5f;
                for (int i = 0; i < list.Count; i++) list[i].xOffset += center;
                cursor += w + kGroupGap;
            }
        }

        List<NodeView> NodesOfKind(string kind)
        {
            var list = new List<NodeView>();
            for (int i = 0; i < m_Views.Count; i++)
                if (m_Views[i].node.kind == kind) list.Add(m_Views[i]);
            return list;
        }

        NodeView CreateView(V5CanvasNode node)
        {
            var root = V5SpatialKit.CreateCard(m_Root, "Node_" + node.id, "ACT_V5_NODE_" + node.id,
                new Vector2(kCardW, kCardH), V5SpatialKit.KindColor(node.kind), true, SpatialUiKit.CornerCard);
            root.localScale = Vector3.one;
            var outline = Sp01RailGfx.Plate("Outline", root, new Vector2(kCardW + 0.016f, kCardH + 0.016f),
                V5SpatialKit.Gold, 0.005f, SpatialUiKit.CornerCard);
            if (outline != null) outline.gameObject.SetActive(false);
            var accent = Sp01RailGfx.Quad("Accent", root, new Vector2(0.007f, kCardH - 0.05f),
                V5SpatialKit.KindAccent(node.kind), -0.002f);
            if (accent != null) accent.localPosition = new Vector3(-kCardW * 0.5f + 0.016f, 0f, -0.002f);
            string title = V5SpatialKit.KindLabel(node.kind) + " · " + (node.title ?? "");
            V5SpatialKit.AddLabel(root, "Title", V5SpatialKit.Shorten(title, 14), kCardW - 0.05f, 0.055f, 64f,
                SpatialUiKit.TextPrimary, TextAlignmentOptions.Left, -0.003f, 0.026f);
            V5SpatialKit.AddLabel(root, "Sub", V5SpatialKit.Shorten(SubtitleOf(node), 22), kCardW - 0.05f, 0.036f, 36f,
                V5SpatialKit.TextSoft, TextAlignmentOptions.Left, -0.003f, -0.04f);
            V5SpatialKit.SetLayer(root.gameObject, 5);
            return new NodeView { node = node, root = root, outline = outline };
        }

        static string SubtitleOf(V5CanvasNode node)
        {
            switch (node.kind)
            {
                case V5NodeKinds.Subject:
                    return string.IsNullOrEmpty(node.subjectId) ? "待登记主体" : "已登记 · " + node.subjectId;
                case V5NodeKinds.CameraShot:
                    return "机位 " + (string.IsNullOrEmpty(node.camera) ? "A" : node.camera)
                        + " · " + node.durationSeconds.ToString("0.#") + "s";
                case V5NodeKinds.Stage:
                    return string.IsNullOrEmpty(node.resultRef) ? "等待参数化建景" : "网格 " + node.resultRef;
                case V5NodeKinds.RoughCut:
                    return string.IsNullOrEmpty(node.body) ? "等待 AI 粗剪" : node.body;
                default:
                    return string.IsNullOrEmpty(node.body) ? "画布节点" : node.body;
            }
        }

        void BuildBackdrop()
        {
            if (Application.isMobilePlatform || m_Backdrop == null || m_Views.Count == 0) return;
            for (int i = 0; i < 5; i++)
            {
                var panel = Sp01RailGfx.Plate("ArcPanel_" + i, m_Backdrop, new Vector2(0.64f, 0.46f),
                    new Color(0.035f, 0.04f, 0.05f, 0.16f), 0f, SpatialUiKit.CornerWindow);
                if (panel != null)
                {
                    panel.gameObject.SetActive(false);
                    m_BackdropPanels.Add(panel);
                }
            }
        }

        public void SelectNode(string nodeId)
        {
            m_Selected = string.IsNullOrEmpty(nodeId) ? "" : nodeId;
            LastNote = string.IsNullOrEmpty(m_Selected) ? "画布：取消选中" : "画布：选中 " + m_Selected;
        }

        public void SetHoverNode(string nodeId) => m_Hovered = string.IsNullOrEmpty(nodeId) ? "" : nodeId;

        public bool TryGetNode(string nodeId, out V5CanvasNode node)
        {
            node = null;
            if (!m_ById.TryGetValue(nodeId ?? "", out var view)) return false;
            node = view.node;
            return true;
        }

        public bool TryNodeWorldPosition(string nodeId, out Vector3 pos)
        {
            pos = Vector3.zero;
            if (!m_ById.TryGetValue(nodeId ?? "", out var view) || view.root == null) return false;
            pos = view.root.position;
            return true;
        }

        void LateUpdate()
        {
            if (!m_Built || !m_Open || m_Root == null || !m_Root.gameObject.activeSelf) return;
            LayoutNow();
            UpdateTether();
            LayoutBottomBar();
        }

        void LayoutNow()
        {
            var cam = Camera.main;
            if (cam == null) return;
            var head = V5SpatialKit.Head(cam);
            if (head == null) head = cam.transform;
            Vector3 eye = head.position;
            var stage = Sp01Root.Instance != null ? Sp01Root.Instance.Stage : null;
            Vector3 focus = stage != null ? stage.position : eye + head.forward * 2f;
            Vector3 flat = Vector3.ProjectOnPlane(focus - eye, Vector3.up);
            if (flat.sqrMagnitude < 0.04f) flat = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (flat.sqrMagnitude < 0.0001f) flat = Vector3.forward;
            flat.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, flat);
            float horiz = Vector3.ProjectOnPlane(focus - eye, Vector3.up).magnitude;
            float radius = Mathf.Clamp(horiz + 0.32f, 2.2f, 4.5f);
            float vfov = Mathf.Max(20f, cam.fieldOfView);
            float halfTan = Mathf.Tan(vfov * 0.5f * Mathf.Deg2Rad);

            LayoutBackdrop(cam, eye, flat, right, radius, vfov, halfTan);

            for (int i = 0; i < m_Views.Count; i++)
            {
                var v = m_Views[i];
                if (v.root == null) continue;
                float yaw = v.xOffset / radius;
                Vector3 dir = flat * Mathf.Cos(yaw) + right * Mathf.Sin(yaw);
                float x = eye.x + dir.x * radius;
                float z = eye.z + dir.z * radius;
                float rowVp = v.yOffset / (radius * 2f * halfTan);
                float targetVy = Mathf.Clamp(kViewBandY + rowVp, 0.62f, 0.955f);
                float y = SolveViewportY(cam, x, z, targetVy);
                Vector3 pos = new Vector3(x, y, z);
                v.worldPos = pos;
                v.root.SetPositionAndRotation(pos, Quaternion.LookRotation(pos - eye, Vector3.up));
                bool hot = string.Equals(v.node.id, m_Selected, System.StringComparison.OrdinalIgnoreCase)
                           || string.Equals(v.node.id, m_Hovered, System.StringComparison.OrdinalIgnoreCase);
                if (v.outline != null && v.outline.gameObject.activeSelf != hot) v.outline.gameObject.SetActive(hot);
            }
            UpdateEdges(eye);
        }

        void LayoutBackdrop(Camera cam, Vector3 eye, Vector3 flat, Vector3 right, float radius, float vfov, float halfTan)
        {
            if (m_BackdropPanels.Count == 0) return;
            int segs = m_BackdropPanels.Count;
            float width = Mathf.Max(0.8f, m_FlowWidth + 0.34f);
            float segW = width / segs + 0.06f;
            float rBack = radius + 0.12f;
            float h = Mathf.Max(0.42f, kRowStep * (m_MaxRows - 1) + kCardH + 0.20f);
            for (int i = 0; i < segs; i++)
            {
                float t = (i + 0.5f) / segs;
                float xOff = Mathf.Lerp(-width * 0.5f, width * 0.5f, t);
                float yaw = xOff / rBack;
                Vector3 dir = flat * Mathf.Cos(yaw) + right * Mathf.Sin(yaw);
                float x = eye.x + dir.x * rBack;
                float z = eye.z + dir.z * rBack;
                float y = SolveViewportY(cam, x, z, kViewBandY);
                Vector3 pos = new Vector3(x, y, z);
                var panel = m_BackdropPanels[i];
                panel.gameObject.SetActive(true);
                panel.SetPositionAndRotation(pos, Quaternion.LookRotation(pos - eye, Vector3.up));
                panel.localScale = new Vector3(segW, h, 1f);
            }
        }

        /// <summary>给定固定 xz，在相机视口中二分求世界 y，使节点稳稳落在视口带内（默认顶部不被裁）。</summary>
        static float SolveViewportY(Camera cam, float x, float z, float targetViewportY)
        {
            float lo = cam.transform.position.y - 2.5f;
            float hi = cam.transform.position.y + 2.0f;
            for (int i = 0; i < 16; i++)
            {
                float mid = (lo + hi) * 0.5f;
                Vector3 vp = cam.WorldToViewportPoint(new Vector3(x, mid, z));
                if (vp.z <= 0.01f) { lo = mid; continue; }
                if (vp.y < targetViewportY) lo = mid; else hi = mid;
            }
            return (lo + hi) * 0.5f;
        }

        void UpdateEdges(Vector3 eye)
        {
            for (int i = 0; i < m_Edges.Count; i++)
            {
                var ev = m_Edges[i];
                if (ev.line == null || ev.arrow == null) continue;
                if (!m_ById.TryGetValue(ev.edge.from, out var a) || !m_ById.TryGetValue(ev.edge.to, out var b))
                {
                    ev.line.gameObject.SetActive(false);
                    ev.arrow.gameObject.SetActive(false);
                    continue;
                }
                Vector3 pa = a.worldPos, pb = b.worldPos;
                Vector3 dir = pb - pa;
                if (dir.sqrMagnitude < 1e-5f) { ev.line.gameObject.SetActive(false); ev.arrow.gameObject.SetActive(false); continue; }
                dir.Normalize();
                Vector3 start = pa + dir * ExtentAlong(a, dir);
                Vector3 end = pb - dir * ExtentAlong(b, dir);
                Vector3 toEye = (eye - (start + end) * 0.5f).normalized;
                start += toEye * 0.018f;
                end += toEye * 0.018f;
                ev.line.gameObject.SetActive(true);
                ev.arrow.gameObject.SetActive(true);
                V5SpatialKit.SetLine(ev.line, start, end);
                Vector3 side = Vector3.Cross(dir, toEye);
                if (side.sqrMagnitude < 1e-5f) side = Vector3.Cross(dir, Vector3.up);
                side.Normalize();
                Vector3 back = end - dir * 0.045f;
                var arrowPts = new[] { back + side * 0.018f, end, back - side * 0.018f };
                ev.arrow.SetPolyline(arrowPts);

                bool hot = !string.IsNullOrEmpty(m_Selected)
                    && (ev.edge.from == m_Selected || ev.edge.to == m_Selected);
                if (hot != ev.highlighted)
                {
                    ev.highlighted = hot;
                    var col = hot ? V5SpatialKit.Gold : V5SpatialKit.Muted;
                    V5SpatialKit.SetLineColor(ev.line, col);
                    V5SpatialKit.SetLineColor(ev.arrow, col);
                }
            }
        }

        static float ExtentAlong(NodeView view, Vector3 worldDir)
        {
            if (view == null || view.root == null) return 0.15f;
            Vector3 local = view.root.InverseTransformDirection(worldDir);
            float tx = Mathf.Abs(local.x) > 1e-4f ? (kCardW * 0.5f) / Mathf.Abs(local.x) : float.MaxValue;
            float ty = Mathf.Abs(local.y) > 1e-4f ? (kCardH * 0.5f) / Mathf.Abs(local.y) : float.MaxValue;
            float t = Mathf.Min(tx, ty);
            return Mathf.Clamp(t, 0.05f, 0.25f);
        }

        void UpdateTether()
        {
            if (m_Tether == null) return;
            string id = !string.IsNullOrEmpty(m_Selected) ? m_Selected : m_Hovered;
            if (string.IsNullOrEmpty(id) || !m_ById.TryGetValue(id, out var view) || view.root == null || m_Shell == null)
            {
                if (m_Tether.gameObject.activeSelf) m_Tether.gameObject.SetActive(false);
                return;
            }
            if (!m_Shell.ResolveTetherTarget(view.node, view.root.position, out Vector3 target))
            {
                if (m_Tether.gameObject.activeSelf) m_Tether.gameObject.SetActive(false);
                return;
            }
            Vector3 from = view.root.position - Vector3.up * 0.075f;
            Vector3 ctrl = (from + target) * 0.5f + Vector3.up * 0.22f;
            const int steps = 12;
            var pts = new Vector3[steps];
            for (int i = 0; i < steps; i++)
            {
                float t = (float)i / (steps - 1);
                Vector3 a = Vector3.Lerp(from, ctrl, t);
                Vector3 b = Vector3.Lerp(ctrl, target, t);
                pts[i] = Vector3.Lerp(a, b, t);
            }
            m_Tether.SetPolyline(pts);
            if (!m_Tether.gameObject.activeSelf) m_Tether.gameObject.SetActive(true);
        }

        void LayoutBottomBar()
        {
            if (m_BottomBar == null) return;
            var cam = Camera.main;
            if (cam == null) return;
            Transform basis = Application.isMobilePlatform ? (V5SpatialKit.Head(cam) ?? cam.transform) : cam.transform;
            Vector3 pos = basis.position + basis.forward * 0.98f - basis.up * 0.25f;
            if (Application.isMobilePlatform) pos = Sp01UiAnchor.Clamp(pos, 0.10f);
            m_BottomBar.position = pos;
            m_BottomBar.rotation = Quaternion.LookRotation(pos - basis.position, basis.up);
            m_BottomBar.localScale = Vector3.one;
        }
    }
}
