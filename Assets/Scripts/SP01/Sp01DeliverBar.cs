// 交付条：把「导出 / 成片 / AI 提案」从代码能力变成用户能点到的入口。
//
// 为什么需要（2026-12-12 盘点）：
//   Sp01ExportBridge.ExportAllDeliverables / ExportTimelineVideo 与 Sp01AiBridge.RequestProposal
//   在全工程没有任何调用者——功能写完了，但用户点不到，等于没有。
//   工具条九个键位已满（Sp01ToolRail.k_Ids），所以单独开一条随相机的小条，不挤占建景与拍摄键。
//
// 边界：只建按钮与摆位，不写业务状态；点中后走 Sp01Piece → HandleActionTap → Sp01CommandMap.Route
//   的既有链路，业务逻辑仍在各自组件里。录制期间整条隐藏，不干扰表演。

using UnityEngine;
using ShotField.RuntimeUI;

namespace ShotField.SP01
{
    [DisallowMultipleComponent]
    public sealed class Sp01DeliverBar : MonoBehaviour
    {
        const float kBtnW = 0.112f, kBtnH = 0.044f, kGapX = 0.010f, kGapY = 0.010f, kPad = 0.012f;
        static readonly string[] k_Ids = { "ACT_STUDIO", "ACT_EXPORT", "ACT_EXPORT_VIDEO", "ACT_NET_TOGGLE", "ACT_LAB_OPEN", "ACT_AI_PROPOSAL", "ACT_AI_PAUSE", "ACT_AI_UNDO", "ACT_AI_CONFIRM_MODE" };
        static readonly string[] k_Labels = { "工作室", "导出", "成片", "联机", "实验室", "AI提案", "暂停AI", "撤销AI", "需确认" };

        [Tooltip("离眼睛的距离（米），与工具条同层")]
        public float distance = 0.66f;
        [Tooltip("相对视线的下沉量（米）。0.66m 处竖向可视半径约 0.27m，超过就被裁掉")]
        public float drop = 0.185f;
        [Tooltip("相对视线的右移量（米）。0.66m 处横向可视半径约 0.49m")]
        public float right = 0.0f;

        Transform m_Root;
        bool m_Built;
        Sp01OnSite site;
        Transform shotTools;
        Transform review;
        Sp01ExportBridge bridge;
        void PlaceShotTools()
        {
            var cam = Camera.main;
            bool show = cam && site && site.Inside && !V5.V5StudioShellBridge.OwnsOnSiteHud &&
                !Sp01ToolRail.Recording && !Sp01ExportBridge.FilmBusy;
            if (!shotTools && show)
            {
                shotTools = new GameObject("Sp01ShotTools").transform;
                shotTools.SetParent(transform, false);
                Sp01RailGfx.Chip(shotTools, "PushB", Vector3.left*.058f, new Vector2(.108f,.05f), "B机推镜", "ACT_PUSH_B");
                Sp01RailGfx.Chip(shotTools, "RenderB", Vector3.right*.058f, new Vector2(.108f,.05f), "存B出片", "ACT_RENDER_B");
                review = Sp01RailGfx.Chip(shotTools, "Review", new Vector3(.058f,.062f,0), new Vector2(.108f,.05f), "回放成片", "ACT_FILM_REVIEW");
                bridge = FindAnyObjectByType<Sp01ExportBridge>();
                if (!Application.isMobilePlatform)
                    foreach (var r in shotTools.GetComponentsInChildren<Renderer>()) r.gameObject.layer = 5;
            }
            if (!shotTools) return;
            if (review != null)
                review.gameObject.SetActive(bridge && !string.IsNullOrEmpty(bridge.LastVideoPath));
            if (shotTools.gameObject.activeSelf != show) shotTools.gameObject.SetActive(show);
            if (show)
            {
                var head = cam.transform;
                var pos = head.position + head.forward * 0.66f - head.up * 0.175f - head.right * 0.22f;
                shotTools.SetPositionAndRotation(pos, Quaternion.LookRotation(pos - head.position, head.up));
            }
        }
        ScaleRig scaleRig;
        TMPro.TextMeshPro studioLabel;
        Sp01AiBridge aiBridge;
        TMPro.TextMeshPro aiLabel;
        TMPro.TextMeshPro confirmLabel;
        Transform m_PendingRow;
        Sp01ToolRail m_Rail;
        Sp01EditDesk m_EditDesk;
        Sp01NetworkPanel m_NetPanel;
        Sp01LabPanel m_LabPanel;

        /// <summary>自挂载：不改任何既有文件的 Awake。</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Spawn()
        {
            if (FindAnyObjectByType<Sp01DeliverBar>() != null) return;
            new GameObject("[Sp01DeliverBar]").AddComponent<Sp01DeliverBar>();
        }

        void Update()
        {
            if (!m_Built) Build();
            if (m_Root == null) return;
            // 与素材库/剪辑台/联机/实验室面板互补：展开任意大面板或录制期间交付条让位，避免重叠遮挡。
            if (m_Rail == null) m_Rail = FindAnyObjectByType<Sp01ToolRail>();
            if (m_EditDesk == null) m_EditDesk = FindAnyObjectByType<Sp01EditDesk>(FindObjectsInactive.Include);
            if (m_NetPanel == null) m_NetPanel = FindAnyObjectByType<Sp01NetworkPanel>(FindObjectsInactive.Include);
            if (m_LabPanel == null) m_LabPanel = FindAnyObjectByType<Sp01LabPanel>(FindObjectsInactive.Include);
            if (!site) site = FindAnyObjectByType<Sp01OnSite>();
            PlaceShotTools();
            bool modalOpen = (m_EditDesk != null && m_EditDesk.IsOpen)
                          || (m_NetPanel != null && m_NetPanel.IsOpen)
                          || (m_LabPanel != null && m_LabPanel.IsOpen);
            var shell = V5.V5StudioShellBridge.Instance;
            bool hide = (shell && (shell.IsFocusOverlayOpen || shell.ChromeCleared || (shell.Experience != null && !Sp01Projects.Home))) || Sp01Projects.Home || Sp01CaptureIsolation.Suppressed
                     || Sp01Session.Layout == Sp01WorkspaceHost.Mode.Review
                     || Sp01ExportBridge.FilmBusy || Sp01AudienceLab.ActiveReviewing
                     || (site && site.Inside) || Sp01ToolRail.Recording || modalOpen
                     || (m_Rail != null && !m_Rail.Collapsed);
            if (m_Root.gameObject.activeSelf == hide) m_Root.gameObject.SetActive(!hide);
            if (hide) return;
            if (!scaleRig) scaleRig = FindAnyObjectByType<ScaleRig>();
            if (!studioLabel) studioLabel = m_Root.Find("Btn_ACT_STUDIO").GetComponentInChildren<TMPro.TextMeshPro>(true);
            if (studioLabel && scaleRig) studioLabel.text = scaleRig.StudioSelected ? "回透视" : "工作室";
            // 暂停键的文案跟着 AI 状态走：暂停后写「恢复AI」，让导演一眼看出 AI 现在不会动东西。
            if (!aiBridge) aiBridge = FindAnyObjectByType<Sp01AiBridge>();
            if (!aiLabel) { var pauseBtn = m_Root.Find("Btn_ACT_AI_PAUSE"); if (pauseBtn) aiLabel = pauseBtn.GetComponentInChildren<TMPro.TextMeshPro>(true); }
            if (aiLabel && aiBridge) aiLabel.text = aiBridge.Paused ? "恢复AI" : "暂停AI";
            if (!confirmLabel) { var cm = m_Root.Find("Btn_ACT_AI_CONFIRM_MODE"); if (cm) confirmLabel = cm.GetComponentInChildren<TMPro.TextMeshPro>(true); }
            if (confirmLabel && aiBridge) confirmLabel.text = aiBridge.ConfirmMode ? "直接采纳" : "需确认";
            if (m_PendingRow) m_PendingRow.gameObject.SetActive(aiBridge != null && aiBridge.HasPending);
            Follow();
        }

        void Build()
        {
            m_Built = true;
            var go = new GameObject("Sp01DeliverBar");
            m_Root = go.transform;
            // 双行克制排布（上行 5 键交付与空间入口 · 下行 4 键 AI 创作护栏）：
            // 112×44mm 宽按钮确保四字标签完全不折行不截断，24mm 外圆角配 12mm 内边距与 12mm 按钮圆角严格同心。
            const int topCols = 5, botCols = 4;
            float topW = topCols * kBtnW + (topCols - 1) * kGapX;
            float botW = botCols * kBtnW + (botCols - 1) * kGapX;
            float totalH = 2f * kBtnH + kGapY;
            float plateW = topW + kPad * 2f;
            float plateH = totalH + kPad * 2f;
            const float kChipRadiusMm = 12f;

            var plate = Sp01RailGfx.Plate("Plate", m_Root, new Vector2(plateW, plateH),
                                          SpatialUiKit.Window, 0.004f, SpatialUiKit.CornerCard);
            plate.localPosition = new Vector3(0f, 0f, 0.004f);
            float topY = (kBtnH + kGapY) * 0.5f;
            float botY = -topY;
            for (int i = 0; i < k_Ids.Length; i++)
            {
                bool isTop = i < topCols;
                int col = isTop ? i : (i - topCols);
                float rowW = isTop ? topW : botW;
                float x = -rowW * 0.5f + kBtnW * 0.5f + col * (kBtnW + kGapX);
                float y = isTop ? topY : botY;
                // 导出是这条上唯一的金色主操作，其余次操作。
                Sp01RailGfx.Chip(m_Root, "Btn_" + k_Ids[i], new Vector3(x, y, 0f), new Vector2(kBtnW, kBtnH),
                                 k_Labels[i], k_Ids[i], Sp01RailGfx.Role.Control,
                                 i == 1 ? Sp01RailGfx.Emphasis.Primary : Sp01RailGfx.Emphasis.Secondary,
                                 false, kChipRadiusMm);
            }
            // 待确认行：只有 AI 提案被挂起时才出现（采纳 = 写进项目，拒绝 = 丢弃）。
            var row = new GameObject("PendingRow").transform;
            row.SetParent(m_Root, false);
            row.localPosition = new Vector3(0f, plateH * 0.5f + kBtnH * 0.5f + 0.020f, 0f);
            Sp01RailGfx.Plate("PendingPlate", row, new Vector2(2f * kBtnW + kGapX + kPad * 2f, kBtnH + kPad * 2f),
                              SpatialUiKit.Window, 0.004f, SpatialUiKit.CornerCard);
            Sp01RailGfx.Chip(row, "Btn_ACT_AI_APPLY", new Vector3(-(kBtnW + kGapX) * 0.5f, 0f, 0f), new Vector2(kBtnW, kBtnH),
                             "采纳", "ACT_AI_APPLY", Sp01RailGfx.Role.Control, Sp01RailGfx.Emphasis.Primary, false, kChipRadiusMm);
            Sp01RailGfx.Chip(row, "Btn_ACT_AI_REJECT", new Vector3((kBtnW + kGapX) * 0.5f, 0f, 0f), new Vector2(kBtnW, kBtnH),
                             "拒绝", "ACT_AI_REJECT", Sp01RailGfx.Role.Control, Sp01RailGfx.Emphasis.Secondary, false, kChipRadiusMm);
            row.gameObject.SetActive(false);
            m_PendingRow = row;

            if (!Application.isMobilePlatform)
                foreach (var r in m_Root.GetComponentsInChildren<Renderer>(true)) r.gameObject.layer = 5;
        }

        void Follow()
        {
            var cam = Camera.main;
            if (cam == null) return;
            var eye = Sp01UiAnchor.Of(cam);
            var t = m_Root;
            Vector3 want = eye.position
                         + eye.forward * distance
                         + Vector3.down * drop
                         + eye.right * right;
            t.position = Vector3.Lerp(t.position, want, 0.45f);
            var dir = t.position - eye.position;
            if (dir.sqrMagnitude < 0.0001f) return;
            t.rotation = Quaternion.Slerp(t.rotation,
                Quaternion.LookRotation(dir.normalized, Vector3.up) * Quaternion.Euler(-20f, 0f, 0f), 0.35f);
        }
    }
}
