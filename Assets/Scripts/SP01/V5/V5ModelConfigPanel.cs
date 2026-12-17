// V5 AI 模型配置面板（低频设置页）：零成本保底 / 平价普惠 / 顶级全能三档可插拔模型槽。
// 只展示提供商能力分级、本地配置状态（密钥永不回显）、端点模板切换、同步本机凭据与多视角参考导出。
// 面板本身不发起任何网络请求；在线适配器仍由宿主在显式运行时读取配置后构造。

using System.Collections.Generic;
using ShotField.RuntimeUI;
using TMPro;
using UnityEngine;

namespace ShotField.SP01.V5
{
    public sealed class V5ModelConfigPanel : MonoBehaviour
    {
        const float kW = 0.54f;
        const float kH = 0.46f;

        V5StudioShellBridge m_Shell;
        Transform m_Root, m_Card;
        TextMeshPro m_Title, m_Info, m_Cap, m_Key;
        readonly List<Transform> m_Chips = new List<Transform>();
        readonly List<string> m_ChipIds = new List<string>();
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
                new Color32(26, 29, 35, 248), false, SpatialUiKit.CornerCard);
            m_Title = V5SpatialKit.AddLabel(m_Card, "Title", "AI 模型配置", kW - 0.07f, 0.050f, 44f,
                V5SpatialKit.GoldSoft, TextAlignmentOptions.Left, 0f, 0.184f).GetComponentInChildren<TextMeshPro>(true);
            m_Info = V5SpatialKit.AddLabel(m_Card, "Info", "当前：离线保底", kW - 0.07f, 0.030f, 26f,
                SpatialUiKit.TextPrimary, TextAlignmentOptions.Left, 0f, 0.146f).GetComponentInChildren<TextMeshPro>(true);
            m_Cap = V5SpatialKit.AddLabel(m_Card, "Cap", "无 Key 也能完整创作", kW - 0.07f, 0.028f, 23f,
                V5SpatialKit.TextSoft, TextAlignmentOptions.Left, 0f, 0.114f).GetComponentInChildren<TextMeshPro>(true);

            var slots = V5ModelSlots.Slots;
            for (int i = 0; i < slots.Count && i < 8; i++)
            {
                int col = i % 2;
                int row = i / 2;
                float x = col == 0 ? -0.119f : 0.119f;
                float y = 0.068f - row * 0.046f;
                var chip = V5SpatialKit.AddChip(m_Card, "Slot_" + slots[i].id,
                    new Vector3(x, y, 0f), new Vector2(0.225f, 0.038f), slots[i].shortName,
                    "ACT_V5_MC_SEL_" + slots[i].id);
                m_Chips.Add(chip);
                m_ChipIds.Add(slots[i].id);
            }
            m_Key = V5SpatialKit.AddLabel(m_Card, "KeyInfo", "", kW - 0.07f, 0.030f, 23f,
                V5SpatialKit.TextSoft, TextAlignmentOptions.Left, 0f, -0.118f).GetComponentInChildren<TextMeshPro>(true);

            MakeBtn("Sync", "同步凭据", "ACT_V5_MC_SYNC", -0.1785f);
            MakeBtn("Preset", "端点模板", "ACT_V5_MC_PRESET", -0.0595f);
            MakeBtn("Export", "导出视点", "ACT_V5_MC_EXPORTREF", 0.0595f, true);
            MakeBtn("Close", "关闭", "ACT_V5_MC_CLOSE", 0.1785f);
            V5SpatialKit.SetLayer(m_Root.gameObject, 5);
            V5SpatialKit.EnsureDeviceRegistered(m_Root.gameObject);
            m_Root.gameObject.SetActive(false);
            m_Built = true;
        }

        void MakeBtn(string name, string label, string id, float x, bool primary = false)
        {
            V5SpatialKit.AddChip(m_Card, "Btn_" + name, new Vector3(x, -0.186f, 0f),
                new Vector2(0.113f, 0.042f), label, id, primary);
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
            var slot = V5ModelSlots.ActiveSlot;
            if (cmd.StartsWith("ACT_V5_MC_SEL_"))
            {
                string id = cmd.Substring("ACT_V5_MC_SEL_".Length);
                LastNote = V5ModelSlots.SetActiveSlot(id);
                Refresh();
                return LastNote;
            }
            if (cmd == "ACT_V5_MC_SYNC")
            {
                LastNote = slot != null ? V5ModelSlots.SyncLegacyCredential(slot.id) : "模型：无活动槽位";
                Refresh();
                return LastNote;
            }
            if (cmd == "ACT_V5_MC_PRESET")
            {
                LastNote = slot != null ? V5ModelSlots.CycleEndpointPreset(slot.id) : "模型：无活动槽位";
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

        void Refresh()
        {
            if (!m_Built) return;
            var slot = V5ModelSlots.ActiveSlot;
            if (slot == null) return;
            if (m_Info != null)
                m_Info.text = "当前：" + slot.displayName + " · " + slot.tier;
            if (m_Cap != null)
                m_Cap.text = "能力：" + V5SpatialKit.Shorten(slot.capabilityNote, 30);
            if (m_Key != null)
            {
                string ep = string.IsNullOrEmpty(slot.endpoint) ? "本地规则" : V5SpatialKit.Shorten(slot.endpoint.Replace("https://", ""), 22);
                string role = slot.id == "offline" ? "规划：离线" : slot.supportsToolCall ? "规划：可编排工具" : "用途：资产/参考";
                m_Key.text = ep + " · " + V5ModelSlots.KeyStatus(slot) + " · " + role;
            }
            for (int i = 0; i < m_Chips.Count; i++)
            {
                var chip = m_Chips[i];
                if (chip == null) continue;
                bool sel = m_ChipIds[i] == slot.id;
                var st = chip.GetComponent<Sp01ChipState>();
                if (st != null) st.selected = sel;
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
