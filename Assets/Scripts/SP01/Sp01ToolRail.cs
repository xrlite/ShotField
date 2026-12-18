using TMPro;
using UnityEngine;
using ShotField.RuntimeUI;

namespace ShotField.SP01
{
    public sealed class Sp01ToolRail : MonoBehaviour
    {
        public Camera faceCamera;
        public float distance = 0.66f;
        public float drop = 0.20f;
        public float pitch = 20f;
        static readonly string[] k_Ids =
        {
            "ACT_START", "ACT_STOP", "ACT_REPLAY", "ACT_SAVE",
            "ACT_CUTA", "ACT_CUTB", "ACT_NUDGE", "ACT_UNDO", "ACT_ONSITE"
        };
        static readonly string[] k_Labels =
        {
            "开拍", "停止", "回看", "保存",
            "机位A", "机位B", "改镜头", "撤销", "片场"
        };
        const float k_BtnW = 0.150f;
        const float k_BtnH = 0.052f;
        const float k_GapX = 0.018f;
        const float k_GapY = 0.014f;
        const float k_HandleW = 0.076f;
        const float k_HandleH = 0.038f;
        Sp01SpatialChannel m_Channel;
        Transform m_Root;
        Transform m_Plate;
        Transform m_Handle;
        Vector2 m_PlateSize;
        Vector2 m_HandlePos;
        bool m_Built;
        bool m_Visible = true;
        bool m_Collapsed;
        readonly System.Collections.Generic.List<Transform> m_Slots = new System.Collections.Generic.List<Transform>();
        readonly System.Collections.Generic.List<Vector3> m_SlotsPos = new System.Collections.Generic.List<Vector3>();
        internal static string Command(int i) => i==1 ? "ACT_DESK" : k_Ids[i];
        internal static string Caption(int i) => i==1 ? "工作台" : k_Labels[i];
        public bool Collapsed => m_Collapsed;
        /// <summary>整体可见性（剪辑台打开时由它收起来，把整屏让给四张卡）。</summary>
        public bool Visible => m_Visible;
        public void ToggleWrist() { SetWrist(distance > 0.55f); }
        public void SetWrist(bool wrist)
        {
            distance = wrist ? 0.46f : 0.66f;
            drop = wrist ? 0.13f : 0.22f;
            pitch = wrist ? 34f : 20f;
            if (m_Built) SetCollapsed(m_Collapsed);
        }
        void Start()
        {
            gameObject.AddComponent<Sp01WorldTools>();
            Build();
            // 折叠态只剩 7.6cm 把手，用户实测「界面根本看不到」；首屏直接展开，收起仍可点右上角。
            SetCollapsed(false);
            if (GetComponent<Sp01GuideCard>() == null) gameObject.AddComponent<Sp01GuideCard>();
            if (GetComponent<Sp01WorkspaceHost>() == null)
                gameObject.AddComponent<Sp01WorkspaceHost>();
        }
        internal static bool Recording => Sp01Root.Instance && Sp01Root.Instance.Recorder &&
            Sp01Root.Instance.Recorder.CurrentState == ShotField.RuntimeUI.CameraMotionRecorder.State.Recording;
        bool _focused, _wasOpen, _onSite;
        public void PresentOnSite(bool on)
        {
            _onSite = on;
            SetVisible(true);
            SetCollapsed(m_Collapsed);
        }
        Transform _desk;
        Sp01NetworkPanel _netPanel;
        Sp01LabPanel _labPanel;
        void Update()
        {
            if (_focused != Recording)
            {
                _focused = Recording;
                if (_focused) { _desk = transform.Find("[Sp01Workspace_Root]"); _wasOpen = _desk && _desk.gameObject.activeSelf; }
                if (_desk && _wasOpen) _desk.gameObject.SetActive(!_focused);
                SetCollapsed(m_Collapsed);
            }
            if (_focused || _onSite) return;
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null && kb.gKey.wasPressedThisFrame) ToggleWrist();
        }
        void LateUpdate()
        {
            if (!m_Built || !m_Visible) return;
            if (_netPanel == null) _netPanel = FindAnyObjectByType<Sp01NetworkPanel>(FindObjectsInactive.Include);
            if (_labPanel == null) _labPanel = FindAnyObjectByType<Sp01LabPanel>(FindObjectsInactive.Include);
            var shell = V5.V5StudioShellBridge.Instance;
            bool hideForModal = Sp01ExportBridge.FilmBusy
                || (shell && (shell.IsFocusOverlayOpen || shell.ChromeCleared))
                || (_onSite && V5.V5StudioShellBridge.OwnsOnSiteHud)
                             || (_netPanel != null && _netPanel.IsOpen)
                             || (_labPanel != null && _labPanel.IsOpen);
            if (m_Root.gameObject.activeSelf == hideForModal)
                m_Root.gameObject.SetActive(!hideForModal);
            if (hideForModal) return;
            if (m_Channel == null) m_Channel = FindAnyObjectByType<Sp01SpatialChannel>();
            bool freeze = m_Channel != null && m_Channel.IsPointerActive;
            if (!freeze)
            {
                var cam = faceCamera != null ? faceCamera : Camera.main;
                if (cam == null) return;
                var t = m_Root;
                if (_onSite || _focused)
                {
                    // 1:1 片场在设备上仍是窗口：按真实相机位姿摆会被窗口裁掉（2026-12-15 实测界面消失）。
                    // 统一走窗口内代理头，再把落点夹进立方体。
                    var head = Sp01UiAnchor.Of(cam);
                    if (head == null) head = cam.transform;
                    var low = head.position
                            + head.forward * (distance * 0.9f)
                            + head.up * -(distance * 0.23f);
                    low = Sp01UiAnchor.Clamp(low, 0.08f);
                    var toKey = low - head.position;
                    var wantRot = toKey.sqrMagnitude > 0.0001f
                        ? Quaternion.LookRotation(toKey.normalized, head.up) : t.rotation;
                    if ((t.position - low).sqrMagnitude > 0.00015f || Quaternion.Angle(t.rotation, wantRot) > 0.8f)
                    {
                        t.position = Vector3.Lerp(t.position, low, 0.35f);
                        t.rotation = Quaternion.Slerp(t.rotation, wantRot, 0.35f);
                    }
                    for (int i = 0; i < m_Slots.Count; i++)
                    {
                        var lp = m_SlotsPos[i]; lp.z = m_Slots[i].localPosition.z; m_Slots[i].localPosition = lp;
                    }
                    return;
                }
                var eye = Sp01UiAnchor.Of(cam);
                Vector3 want = eye.position
                             + eye.forward * distance
                             + Vector3.down * Mathf.Min(drop, distance * .33f);
                var userDir = want - eye.position;
                var face = userDir.sqrMagnitude > 0.0001f
                    ? Quaternion.LookRotation(userDir.normalized, Vector3.up) * Quaternion.Euler(-pitch, 0f, 0f)
                    : t.rotation;
                if ((t.position - want).sqrMagnitude > 0.00015f || Quaternion.Angle(t.rotation, face) > 0.8f)
                {
                    t.position = Vector3.Lerp(t.position, want, 0.45f);
                    t.rotation = Quaternion.Slerp(t.rotation, face, 0.35f);
                }
            }
            for (int i = 0; i < m_Slots.Count; i++)
            {
                var pos = m_SlotsPos[i]; pos.z = m_Slots[i].localPosition.z; m_Slots[i].localPosition = pos;
            }
        }
        public void SetVisible(bool visible)
        {
            m_Visible = visible;
            if (m_Root != null) m_Root.gameObject.SetActive(visible);
        }
        public void ToggleCollapsed() { SetCollapsed(!m_Collapsed); }
        public void SetCollapsed(bool collapsed)
        {
            if (!m_Built) return;
            var key = m_Slots[_focused ? 1 : 0];
            key.GetComponent<Sp01Piece>().pieceId = _focused ? "ACT_STOP" : "ACT_START";
            key.GetComponentInChildren<TextMeshPro>(true).text = _focused ? "停止" : "开拍";
            // 语义色：录制中是 Recording 红，其余时候开拍是全条唯一的金色主操作。
            // 录制红只属于当前这一支：上一次录制停在槽位 1，松开后它会一直红着
            // （2026-12-15 模拟器实测：停止后「工作台」残留红色，用户会误以为还在录）。
            for (int i = 0; i < m_Slots.Count; i++)
            {
                var st = m_Slots[i].GetComponent<Sp01ChipState>();
                if (st != null) st.tint = null;
            }
            if (_focused)
            {
                var state = key.GetComponent<Sp01ChipState>();
                if (state != null) state.tint = SpatialUiKit.Recording;
            }
            m_Plate.gameObject.SetActive(!_focused && !_onSite);
            for (int i = 0; i < m_Slots.Count; i++) m_Slots[i].localScale = Vector3.one;
            if (_focused || _onSite)
            {
                int idx = _focused ? 1 : 0;
                // 设备端 1:1 需要一个能点的退出口：独立按钮的碰撞体不跟着移动（2026-12-15 实测点不到），
                // 所以直接复用工具条自己的「片场」槽位，并排摆在开拍键右侧。
                bool exit = Application.isMobilePlatform && _onSite;
                for (int i = 0; i < m_Slots.Count; i++) m_Slots[i].gameObject.SetActive(i == idx || (exit && i == 8));
                m_Slots[idx].localScale = Vector3.one * 1.35f;
                m_SlotsPos[idx] = Vector3.zero;
                if (exit)
                {
                    m_Slots[8].localScale = Vector3.one * 1.35f;
                    // 深度往观众方向提（本地 -z）：开拍键在代理头前方 0.59m，窗口里的道具会挡在退出口前面
                    // （2026-12-15 实测射线先命中道具）。提到代理头同层后，窗口内更深处的道具挡不住它。
                    m_SlotsPos[8] = new Vector3(0.25f, 0f, -0.35f);
                    var bp = m_Slots[8].localPosition; bp.z = -0.35f; m_Slots[8].localPosition = bp;
                    var back = m_Slots[8].GetComponentInChildren<TextMeshPro>(true);
                    if (back != null) back.text = "回沙盘";
                }
                return;
            }
            m_Collapsed = collapsed;
            var site = m_Slots[8].GetComponentInChildren<TextMeshPro>(true);
            if (site != null) site.text = "片场";
            var sp = m_Slots[8].localPosition; sp.z = 0f; m_Slots[8].localPosition = sp;
            bool wrist = distance <= 0.55f;
            for (int i = 0; i < k_Ids.Length; i++)
            {
                int slot = i == 7 ? 2 : i;
                bool show = !wrist || i == 0 || i == 1 || i == 3 || i == 7;
                m_Slots[i].gameObject.SetActive(!collapsed && show);
                if (show) m_SlotsPos[i] = wrist
                    ? new Vector3((slot % 2 - .5f) * (k_BtnW + k_GapX), (.5f - slot / 2) * (k_BtnH + k_GapY), 0)
                    : new Vector3((i % 3 - 1) * (k_BtnW + k_GapX), (1 - i / 3) * (k_BtnH + k_GapY), 0);
            }
            m_HandlePos = wrist ? new Vector2(.18f, .084f)
                : new Vector2(m_PlateSize.x / 2 + .012f, m_PlateSize.y / 2 + (collapsed ? .030f : .003f));
            m_SlotsPos[k_Ids.Length] = new Vector3(m_HandlePos.x, m_HandlePos.y, -.002f);
            GetComponent<Sp01WorldTools>().Layout(m_Slots,wrist);
            m_Handle.gameObject.SetActive(true);
            Sp01RailGfx.Resize(m_Plate,
                collapsed ? new Vector2(k_HandleW + 0.028f, k_HandleH + 0.022f)
                          : wrist ? new Vector2(.348f, .134f) : m_PlateSize,
                collapsed || wrist ? SpatialUiKit.CornerCard : SpatialUiKit.CornerWindow);
            m_Plate.localPosition = collapsed ? new Vector3(m_HandlePos.x, m_HandlePos.y, 0.010f)
                                              : new Vector3(0f, 0f, 0.010f);
            var label = m_Handle.GetComponentInChildren<TextMeshPro>(true);
            if (label != null) label.text = collapsed ? "工具" : "收起";
        }
        void Build()
        {
            var cam = faceCamera != null ? faceCamera : Camera.main;
            var go = new GameObject("Sp01ToolRail");
            m_Root = go.transform;
            if (Application.isMobilePlatform) { m_Root.localScale = Vector3.one * 1.65f; drop = 0.06f; }
            if (cam != null)
            {
                m_Root.position = cam.transform.position
                                + cam.transform.forward * distance
                                + Vector3.down * Mathf.Min(drop, distance * .33f);
                m_Root.rotation = Quaternion.LookRotation(
                    m_Root.position - cam.transform.position, Vector3.up) * Quaternion.Euler(-pitch, 0f, 0f);
            }
            int cols = 3;
            float totalW = cols * k_BtnW + (cols - 1) * k_GapX;
            float totalH = 3f * k_BtnH + 2f * k_GapY;   // 9 键 ÷ 3 列 = 3 行
            m_PlateSize = new Vector2(totalW + 0.036f, totalH + 0.030f);
            m_Plate = Sp01RailGfx.Plate("Plate", m_Root, m_PlateSize, SpatialUiKit.Window, 0.010f, SpatialUiKit.CornerWindow);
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
            // 开拍是全条唯一的金色主操作；其余一律次操作，颜色不抢。
            var emphasis = id == "ACT_START" ? Sp01RailGfx.Emphasis.Primary : Sp01RailGfx.Emphasis.Secondary;
            var t = Sp01RailGfx.Chip(m_Root, "Btn_" + id, new Vector3(pos.x, pos.y, z), new Vector2(w, h),
                                     label, id, Sp01RailGfx.Role.Control, emphasis);
            m_Slots.Add(t);
            m_SlotsPos.Add(new Vector3(pos.x, pos.y, z));
            return t;
        }
    }
}
