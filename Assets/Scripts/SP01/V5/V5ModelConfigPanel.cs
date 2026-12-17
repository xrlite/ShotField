// V5 开放模型配置面板：按「导演 AI / 3D 建模 / 生图视觉」三轨独立绑定 Key 与接口，不绑死任何厂商。
// 支持本地免费、常用预设参考、以及剪贴板粘贴「地址|模型|Key」自定义任意未来模型。

using System.Collections.Generic;
using ShotField.RuntimeUI;
using TMPro;
using UnityEngine;

namespace ShotField.SP01.V5
{
    public sealed class V5ModelConfigPanel : MonoBehaviour
    {
        const float kW = 0.56f;
        const float kH = 0.48f;

        V5StudioShellBridge m_Shell;
        Transform m_Root, m_Card;
        TextMeshPro m_Title, m_Summary, m_Cap, m_Key;
        readonly Transform[] m_TrackTabs = new Transform[3];
        static readonly string[] TrackIds = { "llm", "3d", "image" };
        static readonly string[] TrackLabels = { "导演 AI", "3D 建模", "生图视觉" };
        readonly List<Transform> m_Chips = new List<Transform>();
        readonly List<string> m_ChipIds = new List<string>();
        string m_ActiveTrack = "llm";
        bool m_Built;

        public bool IsOpen { get; private set; }
        public string LastNote { get; private set; } = "模型配置：未打开";
        public Transform UiRoot => m_Card;

        public void Build(V5StudioShellBridge shell)
        {
            if (m_Built) return;
            m_Shell = shell;
            var rootGo = new GameObject("[V5ModelConfigPanel]");
            rootGo.transform.SetParent(transform, false);
            m_Root = rootGo.transform;
            m_Card = V5SpatialKit.CreateCard(m_Root, "Card", "", new Vector2(kW, kH),
                V5SpatialKit.CardDark, false, SpatialUiKit.CornerCard);
            m_Title = V5SpatialKit.AddLabel(m_Card, "Title", "AI 与 3D 模型配置", kW - 0.07f, 0.044f, 40f,
                Color.white, TextAlignmentOptions.Left, 0f, 0.194f).GetComponentInChildren<TextMeshPro>(true);
            m_Summary = V5SpatialKit.AddLabel(m_Card, "Info", "三条能力轨独立配 Key，随时可换任意开放模型", kW - 0.07f, 0.026f, 22f,
                V5SpatialKit.TextSoft, TextAlignmentOptions.Left, 0f, 0.158f).GetComponentInChildren<TextMeshPro>(true);

            // 顶部三轨独立切换（导演 AI / 3D 建模 / 生图视觉）
            for (int i = 0; i < 3; i++)
            {
                float x = -0.156f + i * 0.156f;
                m_TrackTabs[i] = V5SpatialKit.AddChip(m_Card, "Track_" + TrackIds[i],
                    new Vector3(x, 0.114f, 0f), new Vector2(0.146f, 0.038f), TrackLabels[i],
                    "ACT_V5_MC_TRACK_" + TrackIds[i]);
            }

            m_Cap = V5SpatialKit.AddLabel(m_Card, "Cap", "", kW - 0.07f, 0.026f, 22f,
                V5SpatialKit.TextSoft, TextAlignmentOptions.Left, 0f, 0.072f).GetComponentInChildren<TextMeshPro>(true);

            // 最多展示当前轨的 6 个模型选项（含本地免费 + 自定义开放接口 + 常用预设）
            for (int i = 0; i < 6; i++)
            {
                int col = i % 2;
                int row = i / 2;
                float x = col == 0 ? -0.122f : 0.122f;
                float y = 0.028f - row * 0.046f;
                var chip = V5SpatialKit.AddChip(m_Card, "SlotChip_" + i,
                    new Vector3(x, y, 0f), new Vector2(0.232f, 0.038f), "", "ACT_V5_MC_SEL_offline");
                m_Chips.Add(chip);
                m_ChipIds.Add("");
            }

            m_Key = V5SpatialKit.AddLabel(m_Card, "KeyInfo", "", kW - 0.07f, 0.028f, 21f,
                V5SpatialKit.TextSoft, TextAlignmentOptions.Left, 0f, -0.110f).GetComponentInChildren<TextMeshPro>(true);
            V5SpatialKit.AddLabel(m_Card, "FormatHint", "粘贴格式：直接贴 Key，或 地址|模型|Key（只存本机）", kW - 0.07f, 0.024f, 18f,
                V5SpatialKit.TextSoft, TextAlignmentOptions.Left, 0f, -0.140f);

            MakeBtn("Sync", "粘贴 Key", "ACT_V5_MC_SYNC", -0.190f, 0.130f);
            MakeBtn("Test", "测试连接", "ACT_V5_MC_TEST", -0.063f);
            MakeBtn("Clear", "清空此轨", "ACT_V5_MC_CLEAR", 0.0605f);
            MakeBtn("Close", "完成关闭", "ACT_V5_MC_CLOSE", 0.184f);
            V5SpatialKit.SetLayer(m_Root.gameObject, 5);
            V5SpatialKit.EnsureDeviceRegistered(m_Root.gameObject);
            m_Root.gameObject.SetActive(false);
            m_Built = true;
        }

        void MakeBtn(string name, string label, string id, float x, float w = 0.105f, bool primary = false)
        {
            V5SpatialKit.AddChip(m_Card, "Btn_" + name, new Vector3(x, -0.194f, 0f),
                new Vector2(w, 0.042f), label, id, primary);
        }

        public void SetVisible(bool visible)
        {
            if (!m_Built || m_Root == null) return;
            bool want = IsOpen && visible;
            if (m_Root.gameObject.activeSelf != want) m_Root.gameObject.SetActive(want);
        }

        public void Open()
        {
            if (!m_Built) return;
            if (m_Shell != null) m_Shell.NotifyOverlayOpened("model");
            IsOpen = true;
            if (m_Root != null) m_Root.gameObject.SetActive(true);
            Refresh();
            LayoutNow();
        }

        public void Close()
        {
            IsOpen = false;
            if (m_Root != null) m_Root.gameObject.SetActive(false);
            LastNote = "模型配置：已关闭";
        }

        public string Toggle()
        {
            if (IsOpen) Close(); else { Open(); LastNote = "模型配置：已打开"; }
            return LastNote;
        }

        public string HandleCommand(string cmd)
        {
            if (!m_Built) return "模型配置：未就绪";
            if (cmd == "ACT_V5_MC_CLOSE") { Close(); return LastNote; }
            if (!IsOpen) Open();
            if (cmd.StartsWith("ACT_V5_MC_TRACK_"))
            {
                m_ActiveTrack = cmd.Substring("ACT_V5_MC_TRACK_".Length);
                var cur = V5ModelSlots.ActiveOfTrack(m_ActiveTrack);
                if (cur != null) V5ModelSlots.SetActiveSlot(cur.id);
                LastNote = "已切至 " + TrackName(m_ActiveTrack) + " 独立配置";
                Refresh();
                return LastNote;
            }
            if (cmd.StartsWith("ACT_V5_MC_SEL_"))
            {
                string id = cmd.Substring("ACT_V5_MC_SEL_".Length);
                var found = V5ModelSlots.Find(id);
                if (found != null && !string.IsNullOrEmpty(found.track)) m_ActiveTrack = found.track;
                LastNote = V5ModelSlots.SetActiveSlot(id);
                Refresh();
                return LastNote;
            }
            var slot = V5ModelSlots.ActiveOfTrack(m_ActiveTrack);
            if (cmd == "ACT_V5_MC_SYNC")
            {
                LastNote = slot != null ? V5ModelSlots.PasteFromClipboardOrSync(slot.id) : "请先选定模型";
                Refresh();
                return LastNote;
            }
            if (cmd == "ACT_V5_MC_TEST")
            {
                LastNote = slot != null ? V5ModelSlots.TestSlot(slot.id) : "请先选定模型";
                Refresh();
                return LastNote;
            }
            if (cmd == "ACT_V5_MC_CLEAR")
            {
                if (slot == null) { LastNote = "请先选定模型"; return LastNote; }
                int cleared = V5ModelSlots.ClearTrackKeys(slot.track);
                LastNote = cleared > 0 ? "已清空本轨密钥 " + cleared + " 项（其它轨不受影响）" : TrackName(slot.track) + " 轨暂无可清空的密钥";
                Refresh();
                return LastNote;
            }
            if (cmd == "ACT_V5_MC_PRESET")
            {
                LastNote = slot != null ? V5ModelSlots.CycleEndpointPreset(slot.id) : "请先选定模型";
                Refresh();
                return LastNote;
            }
            if (cmd == "ACT_V5_MC_EXPORTREF")
            {
                string proj = m_Shell != null ? m_Shell.ActiveProjectId() : V5HarnessKernel.Shared.ActiveProjectId();
                var manifest = V5ModelSlots.ExportViewpointReferences(proj);
                LastNote = "多视角参考：已导出 " + manifest.views.Count + " 张视图 + 清单";
                Refresh();
                return LastNote;
            }
            LastNote = "模型配置：未知操作 " + cmd;
            return LastNote;
        }

        static string TrackName(string t) => t == "3d" ? "3D 建模" : t == "image" ? "生图视觉" : "导演 AI";

        void Refresh()
        {
            if (!m_Built) return;
            for (int i = 0; i < 3; i++)
            {
                var st = m_TrackTabs[i] != null ? m_TrackTabs[i].GetComponent<Sp01ChipState>() : null;
                if (st != null) st.selected = TrackIds[i] == m_ActiveTrack;
            }
            var list = V5ModelSlots.SlotsOfTrack(m_ActiveTrack);
            var active = V5ModelSlots.ActiveOfTrack(m_ActiveTrack);
            if (m_Summary != null) m_Summary.text = V5ModelSlots.StatusSummary() + "（各轨独立 Key）";
            if (m_Cap != null && active != null)
                m_Cap.text = active.displayName + " · " + V5SpatialKit.Shorten(active.capabilityNote, 24);
            if (m_Key != null && active != null)
            {
                string ep = string.IsNullOrEmpty(active.endpoint) ? "本地运行" : V5SpatialKit.Shorten(active.endpoint.Replace("https://", ""), 20);
                m_Key.text = "接口：" + ep + " · 模型：" + active.model + " · " + V5ModelSlots.KeyStatus(active);
            }
            for (int i = 0; i < m_Chips.Count; i++)
            {
                var chip = m_Chips[i];
                if (chip == null) continue;
                bool show = i < list.Count;
                chip.gameObject.SetActive(show);
                if (!show) continue;
                var item = list[i];
                m_ChipIds[i] = item.id;
                var piece = chip.GetComponent<Sp01Piece>();
                if (piece != null) piece.pieceId = "ACT_V5_MC_SEL_" + item.id;
                var lbl = V5SpatialKit.LabelOf(chip);
                if (lbl != null) lbl.text = item.shortName;
                var st = chip.GetComponent<Sp01ChipState>();
                if (st != null) st.selected = active != null && active.id == item.id;
            }
        }

        void LateUpdate()
        {
            if (!m_Built || !IsOpen || m_Root == null || !m_Root.gameObject.activeSelf) return;
            LayoutNow();
        }

        void LayoutNow()
        {
            var cam = Camera.main;
            if (cam == null || m_Card == null) return;
            Transform basis = Application.isMobilePlatform ? (V5SpatialKit.Head(cam) ?? cam.transform) : cam.transform;
            Vector3 pos = basis.position + basis.forward * 1.12f - basis.up * 0.05f;
            if (Application.isMobilePlatform) pos = Sp01UiAnchor.Clamp(pos, 0.10f);
            m_Card.position = pos;
            m_Card.rotation = Quaternion.LookRotation(pos - basis.position, basis.up);
            m_Card.localScale = Vector3.one;
        }
    }
}
