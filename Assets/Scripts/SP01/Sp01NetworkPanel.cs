using ShotField.Core;
using ShotField.RuntimeUI;
using TMPro;
using UnityEngine;

namespace ShotField.SP01
{
    /// <summary>
    /// 基于 Sp01RailGfx 的 SP01 世界空间多人联机面板（替代旧 Canvas 版 VrNetworkPanel）。
    /// 支持身份切换（导演/演员/观众试看）、局域网扫房、开局/加入/回环自测/断开、预设场记批注与实时回执。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Sp01NetworkPanel : MonoBehaviour
    {
        const float kPlateW = 0.62f;
        const float kPlateH = 0.43f;
        const float kChipRadiusMm = 12f; // 32mm 外圆角 - 20mm 内边距 = 12mm 同心圆角

        public bool IsOpen { get; private set; }
        public Transform Root => m_Root;

        Transform m_Root;
        TextMeshPro m_StatusLabel;
        TextMeshPro m_RoleChipLabel;
        TextMeshPro m_RoomLabel;
        bool m_Built;

        public static Sp01NetworkPanel Ensure()
        {
            var existing = FindAnyObjectByType<Sp01NetworkPanel>(FindObjectsInactive.Include);
            if (existing != null) return existing;
            var go = new GameObject("[Sp01NetworkPanel]");
            return go.AddComponent<Sp01NetworkPanel>();
        }

        public bool Toggle()
        {
            SetOpen(!IsOpen);
            return IsOpen;
        }

        public void SetOpen(bool open)
        {
            if (open)
            {
                var lab = FindAnyObjectByType<Sp01LabPanel>(FindObjectsInactive.Include);
                if (lab != null && lab.IsOpen) lab.SetOpen(false);
                var desk = FindAnyObjectByType<Sp01EditDesk>(FindObjectsInactive.Include);
                if (desk != null && desk.IsOpen) desk.Handle("ACT_DESK_CLOSE");
            }
            IsOpen = open;
            if (open && !m_Built) Build();
            if (m_Root != null)
            {
                m_Root.gameObject.SetActive(open && !ShouldHide());
                if (open)
                {
                    PlaceImmediately();
                    Refresh();
                }
            }
        }

        void OnDestroy()
        {
            if (m_Root != null) Destroy(m_Root.gameObject);
        }

        void OnEnable()
        {
            var bridge = Sp01NetworkBridge.Ensure();
            if (bridge != null) bridge.StateChanged += Refresh;
        }

        void OnDisable()
        {
            if (Sp01NetworkBridge.Instance != null)
                Sp01NetworkBridge.Instance.StateChanged -= Refresh;
        }

        void Update()
        {
            if (!IsOpen)
            {
                if (m_Root != null && m_Root.gameObject.activeSelf) m_Root.gameObject.SetActive(false);
                return;
            }
            if (!m_Built) Build();
            if (m_Root == null) return;

            bool hide = ShouldHide();
            if (m_Root.gameObject.activeSelf == hide) m_Root.gameObject.SetActive(!hide);
            if (hide) return;

            Follow();
        }

        static bool ShouldHide()
        {
            return Sp01CaptureIsolation.Suppressed || Sp01ToolRail.Recording || Sp01ExportBridge.FilmBusy;
        }

        void Build()
        {
            if (m_Built) return;
            m_Built = true;

            // 先保持父链激活完成全部构造与设备登记，再按 IsOpen 切换显隐。
            var go = new GameObject("Sp01NetworkPanel");
            m_Root = go.transform;

            Sp01RailGfx.Plate("Plate", m_Root, new Vector2(kPlateW, kPlateH), SpatialUiKit.Window, 0.008f, SpatialUiKit.CornerWindow);

            var title = new GameObject("Title").transform;
            title.SetParent(m_Root, false);
            title.localPosition = new Vector3(-0.090f, 0.165f, 0f);
            Sp01RailGfx.Label(title, "联机同场 · 多人协作", 0.39f, 0.042f, Sp01RailGfx.Role.Section, SpatialUiKit.TextPrimary);
            var titleTmp = title.GetComponentInChildren<TextMeshPro>(true);
            if (titleTmp != null) titleTmp.alignment = TextAlignmentOptions.MidlineLeft;

            Sp01RailGfx.Chip(m_Root, "Btn_Close", new Vector3(0.235f, 0.165f, 0f), new Vector2(0.11f, 0.040f),
                "收起", "ACT_NET_TOGGLE", Sp01RailGfx.Role.Control, Sp01RailGfx.Emphasis.Secondary, false, kChipRadiusMm);

            // 状态摘要卡（圆角玻璃子卡：CornerCard 20mm，留出舒适内边距）
            var infoCard = Sp01RailGfx.Plate("InfoCard", m_Root, new Vector2(0.58f, 0.088f), SpatialUiKit.Card, 0.002f, 20f);
            infoCard.localPosition = new Vector3(0f, 0.086f, 0.002f);

            var statusGo = new GameObject("Status").transform;
            statusGo.SetParent(m_Root, false);
            statusGo.localPosition = new Vector3(0f, 0.104f, -0.001f);
            Sp01RailGfx.Label(statusGo, "状态：未连接", 0.54f, 0.038f, Sp01RailGfx.Role.Caption, SpatialUiKit.TextPrimary);
            m_StatusLabel = statusGo.GetComponentInChildren<TextMeshPro>(true);
            if (m_StatusLabel != null)
            {
                m_StatusLabel.textWrappingMode = TextWrappingModes.Normal;
                m_StatusLabel.alignment = TextAlignmentOptions.MidlineLeft;
            }

            var roomGo = new GameObject("RoomInfo").transform;
            roomGo.SetParent(m_Root, false);
            roomGo.localPosition = new Vector3(0f, 0.064f, -0.001f);
            Sp01RailGfx.Label(roomGo, "场景：SP01 · 支持同机回环与局域网发现", 0.54f, 0.032f, Sp01RailGfx.Role.Caption, SpatialUiKit.TextSecondary);
            m_RoomLabel = roomGo.GetComponentInChildren<TextMeshPro>(true);
            if (m_RoomLabel != null) m_RoomLabel.alignment = TextAlignmentOptions.MidlineLeft;

            // Row 1: Role + Host + Scan + Join (总宽 4*0.136 + 3*0.012 = 0.580m)
            var roleChip = Sp01RailGfx.Chip(m_Root, "Btn_Role", new Vector3(-0.222f, -0.006f, 0f), new Vector2(0.136f, 0.046f),
                "身份:导演", "ACT_NET_ROLE", Sp01RailGfx.Role.Control, Sp01RailGfx.Emphasis.Secondary, false, kChipRadiusMm);
            m_RoleChipLabel = roleChip.GetComponentInChildren<TextMeshPro>(true);

            Sp01RailGfx.Chip(m_Root, "Btn_Host", new Vector3(-0.074f, -0.006f, 0f), new Vector2(0.136f, 0.046f),
                "开局", "ACT_NET_HOST", Sp01RailGfx.Role.Control, Sp01RailGfx.Emphasis.Primary, false, kChipRadiusMm);
            Sp01RailGfx.Chip(m_Root, "Btn_Scan", new Vector3(0.074f, -0.006f, 0f), new Vector2(0.136f, 0.046f),
                "扫房", "ACT_NET_SCAN", Sp01RailGfx.Role.Control, Sp01RailGfx.Emphasis.Secondary, false, kChipRadiusMm);
            Sp01RailGfx.Chip(m_Root, "Btn_Join", new Vector3(0.222f, -0.006f, 0f), new Vector2(0.136f, 0.046f),
                "加入", "ACT_NET_JOIN", Sp01RailGfx.Role.Control, Sp01RailGfx.Emphasis.Secondary, false, kChipRadiusMm);

            // Row 2: Loopback self-test + Disconnect (总宽 2*0.284 + 0.012 = 0.580m)
            Sp01RailGfx.Chip(m_Root, "Btn_Loopback", new Vector3(-0.148f, -0.068f, 0f), new Vector2(0.284f, 0.044f),
                "本机回环联机自测", "ACT_NET_LOOPBACK", Sp01RailGfx.Role.Control, Sp01RailGfx.Emphasis.Secondary, false, kChipRadiusMm);
            Sp01RailGfx.Chip(m_Root, "Btn_Disconnect", new Vector3(0.148f, -0.068f, 0f), new Vector2(0.284f, 0.044f),
                "断开连接", "ACT_NET_DISCONNECT", Sp01RailGfx.Role.Control, Sp01RailGfx.Emphasis.Secondary, false, kChipRadiusMm);

            // Row 3: Preset Comments (总宽 3*0.185 + 2*0.0125 = 0.580m)
            for (int i = 0; i < Sp01NetworkBridge.PresetComments.Length; i++)
            {
                float x = (i - 1) * 0.1975f;
                Sp01RailGfx.Chip(m_Root, "Btn_Comment_" + i, new Vector3(x, -0.128f, 0f), new Vector2(0.185f, 0.042f),
                    "批注:" + Sp01NetworkBridge.PresetComments[i], "ACT_NET_COMMENT_" + i,
                    Sp01RailGfx.Role.Caption, Sp01RailGfx.Emphasis.Secondary, false, kChipRadiusMm);
            }

            var hintGo = new GameObject("RoleHint").transform;
            hintGo.SetParent(m_Root, false);
            hintGo.localPosition = new Vector3(0f, -0.178f, 0f);
            Sp01RailGfx.Label(hintGo, "权限：导演主导机位与护照 · 演员同步位姿 · 观众只读批注", 0.56f, 0.028f,
                Sp01RailGfx.Role.Caption, SpatialUiKit.TextSecondary);

            if (!Application.isMobilePlatform)
            {
                foreach (var r in m_Root.GetComponentsInChildren<Renderer>(true))
                    r.gameObject.layer = 5;
            }
            if (Application.isMobilePlatform) Sp01DeviceRegister.Ensure(m_Root.gameObject);

            Refresh();
            m_Root.gameObject.SetActive(IsOpen && !ShouldHide());
            if (IsOpen) PlaceImmediately();
        }

        public void Refresh()
        {
            if (!m_Built) return;
            var bridge = Sp01NetworkBridge.Instance;
            if (bridge == null) return;

            if (m_RoleChipLabel != null)
            {
                string shortRole = bridge.SelectedRole == ParticipantRole.Director ? "导演"
                    : bridge.SelectedRole == ParticipantRole.Actor ? "演员"
                    : bridge.SelectedRole == ParticipantRole.Producer ? "制片" : "观众";
                m_RoleChipLabel.text = "身份:" + shortRole;
            }
            if (m_StatusLabel != null)
            {
                string state = bridge.Session != null ? bridge.Session.State.ToString() : "Disconnected";
                string note = string.IsNullOrEmpty(bridge.LastReceipt) ? bridge.StatusText : bridge.LastReceipt;
                m_StatusLabel.text = $"状态：{state} ｜ {note}";
            }
            if (m_RoomLabel != null)
            {
                int rooms = bridge.DiscoveredRooms.Count;
                string comment = string.IsNullOrEmpty(bridge.LastComment) ? "无" : bridge.LastComment;
                m_RoomLabel.text = $"局域网房间：{rooms} ｜ 同步计数：{bridge.LastAppliedCount} ｜ 批注：{comment}";
            }
        }

        static Vector3 DesiredPosition(Camera cam, Transform eye)
        {
            bool clampedProxy = Vector3.Distance(eye.position, cam.transform.position) > 0.25f;
            float yOffset = clampedProxy ? -0.14f : 0.01f;
            float fwd = clampedProxy ? 0.84f : 0.78f;
            float side = clampedProxy ? 0f : -0.10f;
            return Sp01UiAnchor.Clamp(eye.position + eye.forward * fwd + eye.right * side + eye.up * yOffset, 0.10f);
        }

        void PlaceImmediately()
        {
            var cam = Camera.main;
            if (cam == null || m_Root == null) return;
            var eye = Sp01UiAnchor.Of(cam) ?? cam.transform;
            Vector3 target = DesiredPosition(cam, eye);
            Vector3 dir = target - eye.position;
            Quaternion rot = dir.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(dir.normalized, Vector3.up) : eye.rotation;
            m_Root.SetPositionAndRotation(target, rot);
            m_Root.localScale = Vector3.one * (Application.isMobilePlatform ? 1.35f : 1.0f);
        }

        void Follow()
        {
            var cam = Camera.main;
            if (cam == null || m_Root == null) return;
            var eye = Sp01UiAnchor.Of(cam) ?? cam.transform;
            Vector3 want = DesiredPosition(cam, eye);
            m_Root.position = Vector3.Lerp(m_Root.position, want, 0.35f);
            Vector3 dir = m_Root.position - eye.position;
            if (dir.sqrMagnitude > 1e-4f)
                m_Root.rotation = Quaternion.Slerp(m_Root.rotation, Quaternion.LookRotation(dir.normalized, Vector3.up), 0.35f);
        }
    }
}
