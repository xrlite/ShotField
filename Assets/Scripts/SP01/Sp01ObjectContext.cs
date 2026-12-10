// 对象上下文层：选中沙盘里的演员/摄影机/道具后，在它头上浮一小片只属于它的工具。
// 不做常驻标签（世界是界面），标签只在被选中时出现，且落在对象上方不压住它。
// 为什么动作只有三个：吸附在对象上的工具要能一眼读完，复杂编辑仍然回到专业工作台。
// 边界：只看不写权威项目状态；三个动作全部走 Sp01SpatialChannel.HandleActionTap 同一条业务链。

using TMPro;
using UnityEngine;
using UnityEngine.XR;

namespace ShotField.SP01
{
    [DisallowMultipleComponent]
    public sealed class Sp01ObjectContext : MonoBehaviour
    {
        public Sp01Piece Bound { get; private set; }
        public bool Visible { get; private set; }
        public string LastNote { get; private set; } = "idle";

        const float kBtnW = 0.075f, kBtnH = 0.032f, kGap = 0.006f;

        // 三类对象三套动作：摄影机给取景，表演者给微调，景物给显隐；换对象只换文案与 pieceId。
        static readonly string[][] k_SlotIds =
        {
            new[] { "ACT_CUTA", "ACT_CUTB", "ACT_CTX_CLOSE" },
            new[] { "ACT_NUDGE", "ACT_CTX_SHOWALL", "ACT_CTX_CLOSE" },
            new[] { "ACT_CTX_ISOLATE", "ACT_CTX_SHOWALL", "ACT_CTX_CLOSE" }
        };
        static readonly string[][] k_SlotText =
        {
            new[] { "取景A", "取景B", "关闭" },
            new[] { "微调", "复位", "关闭" },
            new[] { "只看它", "都显示", "关闭" }
        };

        Sp01PointerInput m_Pointer;
        Transform m_Root;
        Transform m_Head;
        TextMeshPro m_Title;
        Sp01Piece[] m_Btns;
        TextMeshPro[] m_Txt;
        Transform m_Link;
        bool m_HandHeld;
        bool m_CycleHeld;

        // 自己兜底建一次：这个组件是运行时挂上去的，不能指望调用方一定记得调 Build。
        void Awake() { if (m_Root == null) Build(null, null); }

        public void Build(Transform parent, Transform head)
        {
            if (m_Root != null) return;
            m_Head = head;
            var root = new GameObject("[Sp01ObjectContext]");
            if (parent != null) root.transform.SetParent(parent, false);
            m_Root = root.transform;

            // 纵向四行：对象名 + 三个动作。横排在这个尺度下按钮会被板边裁掉，纵排每行都能落进板内。
            float w = 0.300f;
            float rowH = 0.034f;
            float gap = 0.007f;
            float h = rowH * 4f + gap * 3f + 0.018f;
            Sp01RailGfx.Quad("Plate", m_Root, new Vector2(w, h),
                new Color(0.055f, 0.060f, 0.068f, 0.94f), 0.002f);

            float yTop = h * 0.5f - 0.009f - rowH * 0.5f;
            m_Btns = new Sp01Piece[3];
            m_Txt = new TextMeshPro[3];
            for (int i = 0; i < 4; i++)
            {
                float y = yTop - i * (rowH + gap);
                if (i == 0)
                {
                    var titleGo = new GameObject("Title");
                    titleGo.transform.SetParent(m_Root, false);
                    titleGo.transform.localPosition = new Vector3(0f, y, -0.003f);
                    Sp01RailGfx.Label(titleGo.transform, "", w - 0.024f, 0.085f, 10f);
                    m_Title = titleGo.GetComponentInChildren<TextMeshPro>();
                    if (m_Title != null)
                    {
                        m_Title.font = Resources.Load<TMP_FontAsset>("Fonts/ShotFieldSansSC SDF");
                        m_Title.color = new Color(0.788f, 0.663f, 0.380f, 1f);
                    }
                }
                else
                {
                    int idx = i - 1;
                    var btn = Sp01RailGfx.Quad("Btn_" + idx, m_Root,
                        new Vector2(w - 0.018f, rowH), new Color(0.110f, 0.120f, 0.135f, 1f), 0.001f);
                    btn.localPosition = new Vector3(0f, y, 0f);
                    var col = btn.gameObject.AddComponent<BoxCollider>();
                    col.size = new Vector3(1f, 1f, 0.02f / Mathf.Max(1e-4f, rowH));
                    var piece = btn.gameObject.AddComponent<Sp01Piece>();
                    piece.pieceId = k_SlotIds[2][idx];
                    m_Btns[idx] = piece;
                    // 挂板根不挂按钮：按钮是 Quad，Label 会按父级缩放反除一次，字就没了。
                    var holder = new GameObject("Txt");
                    holder.transform.SetParent(m_Root, false);
                    holder.transform.localPosition = new Vector3(0f, y, -0.002f);
                    Sp01RailGfx.Label(holder.transform, k_SlotText[2][idx], w - 0.018f, 0.085f, 10f);
                    m_Txt[idx] = holder.GetComponentInChildren<TextMeshPro>();
                }
            }
            root.SetActive(false);
        }

        public void Show(Sp01Piece piece)
        {
            if (m_Root == null) return;
            Bound = piece;
            Visible = piece != null;
            m_Root.gameObject.SetActive(Visible);
            if (piece == null) { LastNote = "ctx:none"; return; }

            int kind = KindOf(piece);
            if (m_Title != null) m_Title.text = k_KindName[kind] + " · " + DisplayName(piece);
            if (m_Btns != null)
            {
                for (int i = 0; i < m_Btns.Length; i++)
                {
                    if (m_Btns[i] != null) m_Btns[i].pieceId = k_SlotIds[kind][i];
                    if (m_Txt != null && m_Txt[i] != null) m_Txt[i].text = k_SlotText[kind][i];
                }
            }
            LastNote = "ctx:" + k_KindName[kind] + "/" + piece.pieceId;
        }

        static readonly string[] k_KindName = { "摄影机", "表演者", "景物" };
        // 0 摄影机 / 1 表演者 / 2 景物。只按名字与 pieceId 判定，不碰任何项目状态。
        static int KindOf(Sp01Piece p)
        {
            var id = p.pieceId ?? "";
            var n = p.gameObject.name;
            if (id.StartsWith("CAM") || n.Contains("Cam") || n.Contains("camera")) return 0;
            if (n.Contains("actor") || n.Contains("Actor") || n.Contains("figure")
                || n.Contains("Cast") || n.Contains("Character")) return 1;
            return 2;
        }

        public void Close() { Show(null); }

        /// <summary>巡回选中：没有手追时用键位/手柄逐个体检对象，选中即出上下文工具。</summary>
        public void Cycle()
        {
            var all = Object.FindObjectsByType<Sp01Piece>(FindObjectsSortMode.None);
            int start = 0;
            for (int i = 0; i < all.Length; i++) if (all[i] == Bound) { start = i + 1; break; }
            for (int k = 0; k < all.Length; k++)
            {
                var p = all[(start + k) % all.Length];
                if (p == null || p.pieceId == null) continue;
                if (p.pieceId.StartsWith("ACT_")) continue;
                Show(p);
                return;
            }
        }

        static string DisplayName(Sp01Piece p)
        {
            var n = p.gameObject.name;
            return string.IsNullOrEmpty(p.pieceId) ? n : p.pieceId;
        }

        void Update()
        {
            // 手柄 primaryButton 换腕位档，无手追踪时这就是「手柄替代入口」（施工令 05A）。
            var rail = GetComponent<Sp01ToolRail>();
            bool down = false;
            var hand = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            if (hand.isValid) hand.TryGetFeatureValue(CommonUsages.primaryButton, out down);
            if (down && !m_HandHeld && rail != null) rail.ToggleWrist();
            m_HandHeld = down;
            bool cycle = false;
            if (hand.isValid) hand.TryGetFeatureValue(CommonUsages.secondaryButton, out cycle);
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if ((cycle && !m_CycleHeld) || (kb != null && kb.cKey.wasPressedThisFrame)) Cycle();
            m_CycleHeld = cycle;
            var pointer = m_Pointer != null ? m_Pointer : (m_Pointer = FindAnyObjectByType<Sp01PointerInput>());
            var cur = pointer != null ? pointer.Current : null;
            if (cur != null && cur != Bound) Show(cur);
        }
        void LateUpdate()
        {
            if (!Visible || m_Root == null || Bound == null) return;
            var cam = m_Head != null ? m_Head : (Camera.main != null ? Camera.main.transform : null);
            if (cam == null) return;
            // 贴在对象头顶，气泡下缘离物体顶留 3cm：指得清归属，又不压住对象本身。
            var anchor = Bound.transform.position + Vector3.up * (Lift(Bound) + 0.26f);
            var back = cam.position - anchor;
            if (back.sqrMagnitude < 1e-5f) return;
            m_Root.position = Vector3.Lerp(m_Root.position, anchor, 0.35f);
            m_Root.rotation = Quaternion.Slerp(m_Root.rotation,
                Quaternion.LookRotation(-back.normalized, Vector3.up), 0.35f);
            m_Root.localScale = Vector3.Lerp(m_Root.localScale, Vector3.one * 1.25f, 0.25f);
        }
        static float Lift(Sp01Piece p)
        {
            var s = p.transform.lossyScale;
            return Mathf.Max(0.05f, s.y * 0.75f);
        }
    }
}
