// 相机上下文胶囊：选中相机时浮在它头顶，调焦距 / 光圈 / ISO / 握持形态 / 录制。
//
// 为什么：用户要的是「拿到相机 → 点录制 → 像用手机一样调参数」，不是去工具条里翻命令。
// 只在选中相机时出现，用完即收；录制键直接复用现有的开拍 / 停止链路（ACT_START / ACT_STOP），
// 所以拍出来的镜头与工具条拍的是同一条链路，不会出现两套录制。
//
// 两类相机都服务：
//   · 素材库拖出来的相机（Sp01CameraItem）：六枚参数键，录制中收成 左转 / 停止 / 右转。
//   · 片场机位 A / B 的机身（Sp01CamBody）：平时给「调机位 / 左转 / 右转」，录制中同样是 左转 / 停止 / 右转。

using UnityEngine;
using ShotField.RuntimeUI;
using ShotField.SP01.V5;

namespace ShotField.SP01
{
    [DisallowMultipleComponent]
    public sealed class Sp01CameraBubble : MonoBehaviour
    {
        const float kChipW = 0.088f, kChipH = 0.036f, kGap = 0.005f;

        Transform m_Root;
        Sp01CameraItem m_Item;
        Sp01CamBody m_Body;
        Sp01WorldTools m_Tools;
        Sp01PointerInput m_Pointer;
        string m_BuiltFor = "";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Spawn()
        {
            if (FindAnyObjectByType<Sp01CameraBubble>() != null) return;
            new GameObject("[Sp01CameraBubble]").AddComponent<Sp01CameraBubble>();
        }

        Sp01EditDesk m_Desk;
        Sp01OnSite m_Site;
        void Update()
        {
            if (m_Tools == null) m_Tools = FindAnyObjectByType<Sp01WorldTools>();
            if (m_Desk == null) m_Desk = FindAnyObjectByType<Sp01EditDesk>();
            if (m_Site == null) m_Site = FindAnyObjectByType<Sp01OnSite>();
            if (m_Pointer == null) m_Pointer = FindAnyObjectByType<Sp01PointerInput>();

            // 机位机身：点一下就记成「选中的那台」，直到用户点了别的东西。
            var piece = m_Pointer != null ? m_Pointer.Current : null;
            if (piece != null)
            {
                var hit = piece.GetComponent<Sp01CamBody>();
                if (hit != null) m_Body = hit;
                else if (m_Body != null && piece.GetComponentInParent<Sp01CamBody>() == null) m_Body = null;
            }
            var item = m_Tools != null && m_Tools.Current != null
                ? m_Tools.Current.GetComponent<Sp01CameraItem>() : null;
            if (m_Body != null) item = null;   // 两类相机互斥：同一时刻只服务先选中的那一个
            if (item != m_Item || m_Body != m_LastBody) { m_Item = item; m_LastBody = m_Body; m_BuiltFor = ""; }

            // V5 产品体验接管后由 V5 自己的顶部/腕表/左卡承担相机控制，旧相机胶囊退场，避免压在底部高频条上。
            bool v5Active = V5StudioShellBridge.Instance != null && V5StudioShellBridge.Instance.Experience != null && !Sp01Projects.Home;
            bool show = (m_Item != null || m_Body != null)
                     && (m_Item == null || m_Item.gameObject.activeInHierarchy)
                     && (m_Body == null || m_Body.gameObject.activeInHierarchy)
                     && !Sp01Session.Replaying && !Sp01ExportBridge.FilmBusy && !Sp01CaptureIsolation.Suppressed
                     && (m_Desk == null || !m_Desk.IsOpen) && (m_Site == null || !m_Site.Inside)
                     && !v5Active;
            if (m_Root != null && m_Root.gameObject.activeSelf != show) m_Root.gameObject.SetActive(show);
            if (!show) return;

            string key = Key();
            if (key != m_BuiltFor) { Rebuild(); SetUiLayer(m_Root); }
            Follow();
        }

        Sp01CamBody m_LastBody;

        string Key() => m_Body != null
            ? "body|" + m_Body.camId + "|" + Sp01ToolRail.Recording
            : m_Item.LensText + "|" + m_Item.form + "|" + m_Item.Following + "|" + Sp01ToolRail.Recording;

        static void SetUiLayer(Transform root)
        {
            if (!root) return;
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 5;
        }

        void Rebuild()
        {
            m_BuiltFor = Key();
            if (m_Root != null) Destroy(m_Root.gameObject);
            var go = new GameObject("Sp01CameraBubble");
            m_Root = go.transform;

            // 两行三列：六枚键排成一行会在 0.66 m 处占到 45°，把场景挤掉。
            float w = kChipW + kGap, h = (kChipH + kGap) * 0.5f;
            // 录制中只留三枚：左转 / 停止 / 右转。手持运镜 = 拖动平移 + 这两枚键转向；
            // 录制时世界工具被锁，相机必须自己能转（2026-12-14 实测：录制中录到的旋转恒为 0°）。
            if (Sp01ToolRail.Recording)
            {
                Chip("TurnL", new Vector3(-w, 0f, 0f), "左转", m_Body != null ? "ACT_CAM_BODY_TURN_L" : "ACT_CAM_TURN_L", false);
                Chip("Rec", new Vector3(0f, 0f, 0f), "停止", "ACT_STOP", true, SpatialUiKit.Recording);
                Chip("TurnR", new Vector3(w, 0f, 0f), "右转", m_Body != null ? "ACT_CAM_BODY_TURN_R" : "ACT_CAM_TURN_R", false);
                return;
            }
            if (m_Body != null)
            {
                // 机位机身：参数在「调机位」页里改，这里只给入口与转向。
                Chip("Tune", new Vector3(-w, 0f, 0f), "调机位", "ACT_CAM_BODY_TUNE", true);
                Chip("TurnL", new Vector3(0f, 0f, 0f), "左转", "ACT_CAM_BODY_TURN_L", false);
                Chip("TurnR", new Vector3(w, 0f, 0f), "右转", "ACT_CAM_BODY_TURN_R", false);
                return;
            }
            Chip("Focal", new Vector3(-w, h, 0f), "焦距 " + m_Item.focalMm.ToString("F0"), "ACT_CAM_FOCAL", false);
            Chip("Aperture", new Vector3(0f, h, 0f), "光圈 f/" + m_Item.aperture.ToString("F1"), "ACT_CAM_APERTURE", false);
            Chip("Iso", new Vector3(w, h, 0f), "ISO " + m_Item.iso.ToString("F0"), "ACT_CAM_ISO", false);
            Chip("Form", new Vector3(-w, -h, 0f), m_Item.form == 0 ? "大相机" : "手机", "ACT_CAM_FORM", false);
            Chip("Follow", new Vector3(0f, -h, 0f), m_Item.Following ? "跟随中" : "跟随", "ACT_CAM_FOLLOW", false);
            Chip("Rec", new Vector3(w, -h, 0f), Sp01ToolRail.Recording ? "停止" : "录制",
                 Sp01ToolRail.Recording ? "ACT_STOP" : "ACT_START", true,
                 Sp01ToolRail.Recording ? SpatialUiKit.Recording : (Color?)null);
        }

        void Chip(string name, Vector3 pos, string text, string id, bool hot, Color? tint = null)
        {
            // 录制是这枚胶囊上唯一的金色主操作；录制中换成 Recording 红。
            var t = Sp01RailGfx.Chip(m_Root, name, pos, new Vector2(kChipW, kChipH), text, id,
                                     Sp01RailGfx.Role.Caption,
                                     hot ? Sp01RailGfx.Emphasis.Primary : Sp01RailGfx.Emphasis.Secondary);
            var state = t.GetComponent<Sp01ChipState>();
            if (state != null && tint.HasValue) state.tint = tint;
        }

        void Follow()
        {
            var cam = Camera.main;
            var target = m_Body != null ? m_Body.transform : (m_Item != null ? m_Item.transform : null);
            if (cam == null || target == null) return;
            Vector3 want = target.position + Vector3.up * (m_Body != null ? 0.12f : 0.10f);
            m_Root.position = Vector3.Lerp(m_Root.position, want, 0.4f);
            var dir = m_Root.position - cam.transform.position;
            if (dir.sqrMagnitude < 1e-6f) return;
            m_Root.rotation = Quaternion.Slerp(m_Root.rotation,
                Quaternion.LookRotation(dir.normalized, Vector3.up), 0.4f);
        }

        /// <summary>参数命令：每点一次在预设档位里循环一格。</summary>
        public string Handle(string commandId)
        {
            if (commandId == "ACT_CAM_BODY_TUNE")
            {
                var tools = FindAnyObjectByType<Sp01WorldTools>();
                if (tools == null || !tools.OpenCameraPage()) return "调机位：现在进不去（拍摄中或剪辑台开着）";
                return "调机位：下方九键改机位，监视器显示它的画面";
            }
            if (commandId == "ACT_CAM_BODY_TURN_L") return m_Body != null ? m_Body.Turn(-15f) : "相机：先点选一台机位";
            if (commandId == "ACT_CAM_BODY_TURN_R") return m_Body != null ? m_Body.Turn(15f) : "相机：先点选一台机位";
            if (m_Item == null) return "相机：先选中一台相机";
            switch (commandId)
            {
                case "ACT_CAM_FOCAL": m_Item.CycleFocal(1); break;
                case "ACT_CAM_APERTURE": m_Item.CycleAperture(1); break;
                case "ACT_CAM_ISO": m_Item.CycleIso(1); break;
                case "ACT_CAM_FORM": m_Item.ToggleForm(); break;
                case "ACT_CAM_TURN_L": m_Item.Turn(-15f); return "相机：左转 15°";
                case "ACT_CAM_TURN_R": m_Item.Turn(15f); return "相机：右转 15°";
                case "ACT_CAM_FOLLOW":
                {
                    // 跟随对象取当前主演：走位排给谁、相机就跟谁。
                    var perf = FindAnyObjectByType<Sp01Performance>();
                    var actor = perf != null && perf.lead != null ? perf.lead : Sp01EntityRegistry.FindLeadActor();
                    return m_Item.ToggleFollow(actor);
                }
                default: return "相机：未知命令";
            }
            return "相机：" + m_Item.LensText + " · " + (m_Item.form == 0 ? "大相机" : "手机")
                 + " · 视角 " + (m_Item.Camera != null ? m_Item.Camera.fieldOfView.ToString("F1") : "?") + "°";
        }
    }
}
