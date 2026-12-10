// 导演工具条：8 个 ACT_ 动作做成看得见、点得中的世界空间按钮，并落实评审 Gate E「工具可收起」。
// 场景里的 Sp01ActionBoard 只挂了 SpatialAdapterNativeText，按钮是空物体、编辑器下不可见。
// 这里只重做呈现与命中，动作一律走 Sp01SpatialChannel.HandleActionTap 同一条业务链；
// 收起态只留右上角一个小把手，视野还给创作世界，不新增任何权威状态。

using TMPro;
using UnityEngine;

namespace ShotField.SP01
{
    [DisallowMultipleComponent]
    public sealed class Sp01ToolRail : MonoBehaviour
    {
        [Tooltip("跟随的相机；留空取 Camera.main")]
        public Camera faceCamera;
        [Tooltip("离相机距离（米）")]
        public float distance = 0.66f;
        [Tooltip("相对视线中心向下偏移（米）")]
        public float drop = 0.20f;
        [Tooltip("面板向用户倾斜的角度")]
        public float pitch = 20f;

        static readonly string[] k_Ids =
        {
            "ACT_START", "ACT_STOP", "ACT_REPLAY", "ACT_SAVE",
            "ACT_CUTA", "ACT_CUTB", "ACT_NUDGE", "ACT_UNDO", "ACT_ONSITE"
        };
        static readonly string[] k_Labels =
        {
            "开拍", "停", "回看", "保存",
            "机位A", "机位B", "改镜头", "撤销", "片场"
        };

        const float k_BtnW = 0.150f;
        const float k_BtnH = 0.062f;
        const float k_GapX = 0.012f;
        const float k_GapY = 0.010f;
        const float k_HandleW = 0.076f;
        const float k_HandleH = 0.038f;

        Transform m_Root;
        Transform m_Plate;
        Transform m_Handle;
        Vector2 m_PlateSize;
        Vector2 m_HandlePos;
        bool m_Built;
        bool m_Visible = true;
        bool m_Collapsed;

        // 按钮的权威布局：UI 只由自己摆放。场景里的摆放存档会把任何 Sp01Piece
        // 当成道具回写位置，若不钉住，按钮会被旧存档拖散。
        readonly System.Collections.Generic.List<Transform> m_Slots = new System.Collections.Generic.List<Transform>();
        readonly System.Collections.Generic.List<Vector3> m_SlotsPos = new System.Collections.Generic.List<Vector3>();

        public bool Collapsed => m_Collapsed;

        // 近场层两档：常态是视线下方的导演工具条；腕位档更近更小、只留 4 个高频动作，
        // 相当于把「随身导演工具」压到手腕高度。真机接上手追后换位置即可，业务入口不变。

        public void ToggleWrist() { SetWrist(distance > 0.55f); }

        public void SetWrist(bool wrist)
        {
            distance = wrist ? 0.46f : 0.66f;
            drop = wrist ? 0.19f : 0.20f;
            pitch = wrist ? 34f : 20f;
            for (int i = 0; i < m_Slots.Count; i++)
            {
                if (m_Slots[i] == null) continue;
                m_Slots[i].gameObject.SetActive(!wrist || i < 4);
            }
        }

        void Start()
        {
            Build();
            // 首屏不摆按钮墙：默认收成一个「工具」把手（施工令 06/12 要求主控面板不长期占据主要视野）。
            SetCollapsed(true);
            if (GetComponent<Sp01WorkspaceHost>() == null)
                gameObject.AddComponent<Sp01WorkspaceHost>();
        }

        void Update()
        {
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null && kb.gKey.wasPressedThisFrame) ToggleWrist();
        }

        void LateUpdate()
        {
            if (!m_Built || !m_Visible) return;
            var cam = faceCamera != null ? faceCamera : Camera.main;
            if (cam == null) return;
            var t = m_Root;
            Vector3 want = cam.transform.position
                         + cam.transform.forward * distance
                         + Vector3.down * drop;
            t.position = Vector3.Lerp(t.position, want, 0.45f);
            var userDir = t.position - cam.transform.position;
            if (userDir.sqrMagnitude > 0.0001f)
            {
                var face = Quaternion.LookRotation(userDir.normalized, Vector3.up)
                         * Quaternion.Euler(-pitch, 0f, 0f);
                t.rotation = Quaternion.Slerp(t.rotation, face, 0.35f);
            }
            for (int i = 0; i < m_Slots.Count; i++)
            {
                if (m_Slots[i].localPosition != m_SlotsPos[i]) m_Slots[i].localPosition = m_SlotsPos[i];
            }
        }

        public void SetVisible(bool visible)
        {
            m_Visible = visible;
            if (m_Root != null) m_Root.gameObject.SetActive(visible);
        }

        public void ToggleCollapsed() { SetCollapsed(!m_Collapsed); }

        /// <summary>收起只留把手，展开恢复两行布局；纯呈现，不动业务状态。</summary>
        public void SetCollapsed(bool collapsed)
        {
            if (!m_Built) return;
            m_Collapsed = collapsed;
            foreach (Transform child in m_Root)
            {
                if (child == m_Plate || child == m_Handle) continue;
                child.gameObject.SetActive(!collapsed);
            }
            if (collapsed)
            {
                m_Plate.localScale = new Vector3(k_HandleW + 0.028f, k_HandleH + 0.022f, 1f);
                m_Plate.localPosition = new Vector3(m_HandlePos.x, m_HandlePos.y, 0.004f);
            }
            else
            {
                m_Plate.localScale = new Vector3(m_PlateSize.x, m_PlateSize.y, 1f);
                m_Plate.localPosition = new Vector3(0f, 0f, 0.004f);
            }
            var label = m_Handle.GetComponentInChildren<TextMeshPro>();
            if (label != null) label.text = collapsed ? "工具" : "收起";
        }

        void Build()
        {
            var cam = faceCamera != null ? faceCamera : Camera.main;
            var go = new GameObject("Sp01ToolRail");
            m_Root = go.transform;
            if (cam != null)
            {
                m_Root.position = cam.transform.position
                                + cam.transform.forward * distance
                                + Vector3.down * drop;
                m_Root.rotation = Quaternion.LookRotation(
                    m_Root.position - cam.transform.position, Vector3.up) * Quaternion.Euler(-pitch, 0f, 0f);
            }

            int cols = 3;
            float totalW = cols * k_BtnW + (cols - 1) * k_GapX;
            float totalH = 3f * k_BtnH + 2f * k_GapY;   // 9 键 ÷ 3 列 = 3 行
            m_PlateSize = new Vector2(totalW + 0.036f, totalH + 0.030f);

            m_Plate = Sp01RailGfx.Quad("Plate", m_Root, m_PlateSize,
                                       new Color(0.075f, 0.082f, 0.095f, 0.86f), -0.004f);
            m_Plate.localPosition = new Vector3(0f, 0f, 0.004f);

            for (int i = 0; i < k_Ids.Length; i++)
            {
                float x = -totalW * 0.5f + k_BtnW * 0.5f + (i % cols) * (k_BtnW + k_GapX);
                float y = totalH * 0.5f - k_BtnH * 0.5f - (i / cols) * (k_BtnH + k_GapY);
                MakeButton(k_Ids[i], k_Labels[i], new Vector2(x, y), k_BtnW, k_BtnH, 0f);
            }

            m_HandlePos = new Vector2(totalW * 0.5f + 0.030f, totalH * 0.5f + 0.018f);
            m_Handle = MakeButton("ACT_PANEL", "收起", m_HandlePos, k_HandleW, k_HandleH, -0.002f);

            m_Built = true;
            m_Root.gameObject.SetActive(m_Visible);
            Debug.Log("[SP01] tool rail built items=" + k_Ids.Length + " handle=1");
        }

        Transform MakeButton(string id, string label, Vector2 pos, float w, float h, float z)
        {
            var btn = new GameObject("Btn_" + id);
            btn.transform.SetParent(m_Root, false);
            btn.transform.localPosition = new Vector3(pos.x, pos.y, z);
            m_Slots.Add(btn.transform);
            m_SlotsPos.Add(new Vector3(pos.x, pos.y, z));

            Sp01RailGfx.Quad("Face", btn.transform, new Vector2(w, h),
                             new Color(0.145f, 0.156f, 0.175f, 0.95f), 0f);
            Sp01RailGfx.Label(btn.transform, label, w, h);

            var box = btn.AddComponent<BoxCollider>();
            box.size = new Vector3(w, h, 0.012f);
            var piece = btn.AddComponent<Sp01Piece>(); piece.pieceId = id;
            return btn.transform;
        }
    }
}
