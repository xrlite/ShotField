// 相机上下文胶囊：选中相机时浮在它头顶，调焦距 / 光圈 / ISO / 握持形态 / 录制。
//
// 为什么：用户要的是「拿到相机 → 点录制 → 像用手机一样调参数」，不是去工具条里翻命令。
// 只在选中相机时出现，用完即收；录制键直接复用现有的开拍 / 停止链路（ACT_START / ACT_STOP），
// 所以拍出来的镜头与工具条拍的是同一条链路，不会出现两套录制。

using UnityEngine;
using ShotField.RuntimeUI;

namespace ShotField.SP01
{
    [DisallowMultipleComponent]
    public sealed class Sp01CameraBubble : MonoBehaviour
    {
        const float kChipW = 0.088f, kChipH = 0.036f, kGap = 0.005f;

        Transform m_Root;
        Sp01CameraItem m_Item;
        Sp01WorldTools m_Tools;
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
            var item = m_Tools != null && m_Tools.Current != null
                ? m_Tools.Current.GetComponent<Sp01CameraItem>() : null;
            if (item != m_Item) { m_Item = item; m_BuiltFor = ""; }

            bool show = m_Item != null && m_Item.gameObject.activeInHierarchy
                     && !Sp01Session.Replaying && !Sp01ExportBridge.FilmBusy && !Sp01CaptureIsolation.Suppressed
                     && (m_Desk == null || !m_Desk.IsOpen) && (m_Site == null || !m_Site.Inside);
            if (m_Root != null && m_Root.gameObject.activeSelf != show) m_Root.gameObject.SetActive(show);
            if (!show) return;

            string key = m_Item.LensText + "|" + m_Item.form + "|" + m_Item.Following + "|" + Sp01ToolRail.Recording;
            if (key != m_BuiltFor) { Rebuild(); SetUiLayer(m_Root); }
            Follow();
        }

        static void SetUiLayer(Transform root)
        {
            if (!root) return;
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 5;
        }

        void Rebuild()
        {
            m_BuiltFor = m_Item.LensText + "|" + m_Item.form + "|" + m_Item.Following + "|" + Sp01ToolRail.Recording;
            if (m_Root != null) Destroy(m_Root.gameObject);
            var go = new GameObject("Sp01CameraBubble");
            m_Root = go.transform;

            // 两行三列：六枚键排成一行会在 0.66 m 处占到 45°，把场景挤掉。
            float w = kChipW + kGap, h = (kChipH + kGap) * 0.5f;
            // 录制中只留三枚：左转 / 停止 / 右转。手持运镜 = 拖动平移 + 这两枚键转向；
            // 录制时世界工具被锁，相机必须自己能转（2026-12-14 实测：录制中录到的旋转恒为 0°）。
            if (Sp01ToolRail.Recording)
            {
                Chip("TurnL", new Vector3(-w, 0f, 0f), "左转", "ACT_CAM_TURN_L", false);
                Chip("Rec", new Vector3(0f, 0f, 0f), "停止", "ACT_STOP", true, SpatialUiKit.Recording);
                Chip("TurnR", new Vector3(w, 0f, 0f), "右转", "ACT_CAM_TURN_R", false);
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
            if (cam == null || m_Item == null) return;
            Vector3 want = m_Item.transform.position + Vector3.up * 0.10f;
            m_Root.position = Vector3.Lerp(m_Root.position, want, 0.4f);
            var dir = m_Root.position - cam.transform.position;
            if (dir.sqrMagnitude < 1e-6f) return;
            m_Root.rotation = Quaternion.Slerp(m_Root.rotation,
                Quaternion.LookRotation(dir.normalized, Vector3.up), 0.4f);
        }

        /// <summary>参数命令：每点一次在预设档位里循环一格。</summary>
        public string Handle(string commandId)
        {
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
