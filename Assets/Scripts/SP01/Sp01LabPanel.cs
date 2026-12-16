using System.Collections.Generic;
using ShotField.Core;
using ShotField.RuntimeUI;
using TMPro;
using UnityEngine;

namespace ShotField.SP01
{
    /// <summary>
    /// 基于 Sp01RailGfx 的 SP01「实验室与观众试看」空间面板：
    /// 集成 LabFeatureFlags 持久化开关、硬件/SDK 就绪摘要、联机同场快捷入口、
    /// 观众试看启动/停止、注意力报告卡与「调机位/重拍」跳转。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Sp01LabPanel : MonoBehaviour
    {
        const float kPlateW = 0.72f;
        const float kPlateH = 0.50f;
        const float kChipRadiusMm = 12f; // 32mm 外圆角 - 20mm 内边距 = 12mm 同心圆角

        public bool IsOpen { get; private set; }
        public Transform Root => m_Root;
        public string LastNote { get; private set; } = "实验室就绪";

        Transform m_Root;
        TextMeshPro m_DiagLabel;
        TextMeshPro m_ReportLabel;
        TextMeshPro m_MrLabel, m_OnlineLabel, m_NetFlagLabel, m_OfflineLabel, m_AudBtnLabel;
        bool m_Built;

        public static Sp01LabPanel Ensure()
        {
            var existing = FindAnyObjectByType<Sp01LabPanel>(FindObjectsInactive.Include);
            if (existing != null) return existing;
            var go = new GameObject("[Sp01LabPanel]");
            return go.AddComponent<Sp01LabPanel>();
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
                var net = FindAnyObjectByType<Sp01NetworkPanel>(FindObjectsInactive.Include);
                if (net != null && net.IsOpen) net.SetOpen(false);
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
            var lab = Sp01AudienceLab.Ensure();
            if (lab != null) lab.StateChanged += Refresh;
        }

        void OnDisable()
        {
            var lab = FindAnyObjectByType<Sp01AudienceLab>(FindObjectsInactive.Include);
            if (lab != null) lab.StateChanged -= Refresh;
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

        public string HandleCommand(string commandId)
        {
            if (string.IsNullOrEmpty(commandId)) return "实验室：空命令";
            var lab = Sp01AudienceLab.Ensure();

            switch (commandId)
            {
                case "ACT_LAB_OPEN":
                    SetOpen(true);
                    LastNote = "实验室：已打开";
                    return LastNote;
                case "ACT_LAB_CLOSE":
                    SetOpen(false);
                    LastNote = "实验室：已收起";
                    return LastNote;
                case "ACT_LAB_TOGGLE":
                    LastNote = Toggle() ? "实验室：已打开" : "实验室：已收起";
                    return LastNote;
                case "ACT_LAB_TOGGLE_MR":
                    LabFeatureFlags.SetMrLabEnabled(!LabFeatureFlags.MrLabEnabled);
                    LastNote = "实验开关 MR：" + (LabFeatureFlags.MrLabEnabled ? "开" : "关");
                    Refresh();
                    return LastNote;
                case "ACT_LAB_TOGGLE_ONLINE":
                    LabFeatureFlags.SetOnlineGenLabEnabled(!LabFeatureFlags.OnlineGenLabEnabled);
                    LastNote = "实验开关 在线生成：" + (LabFeatureFlags.OnlineGenLabEnabled ? "开" : "关");
                    Refresh();
                    return LastNote;
                case "ACT_LAB_TOGGLE_MULTIPLAYER":
                    LabFeatureFlags.SetMultiplayerLabEnabled(!LabFeatureFlags.MultiplayerLabEnabled);
                    LastNote = "实验开关 联机：" + (LabFeatureFlags.MultiplayerLabEnabled ? "开" : "关");
                    Refresh();
                    return LastNote;
                case "ACT_LAB_TOGGLE_OFFLINE":
                    LabFeatureFlags.SetOfflineDemo(!LabFeatureFlags.OfflineDemo);
                    if (FindAnyObjectByType<Sp01AiBridge>() is { } ai)
                        ai.forceOffline = LabFeatureFlags.OfflineDemo;
                    LastNote = "实验开关 离线演示：" + (LabFeatureFlags.OfflineDemo ? "开" : "关");
                    Refresh();
                    return LastNote;
                case "ACT_LAB_AUDIENCE_START":
                    SetOpen(false);
                    lab.StartAudienceReview("actor.lead");
                    LastNote = "观众试看：已进入（头向射线 10Hz）";
                    return LastNote;
                case "ACT_LAB_AUDIENCE_STOP":
                    var report = lab.StopAudienceReview(true);
                    SetOpen(true);
                    Refresh();
                    LastNote = report != null
                        ? $"观众报告：关注 {(report.primaryFocusShare * 100f):F0}% · {report.hotspots.Count} 热点"
                        : "观众试看：已停止";
                    return LastNote;
                case "ACT_LAB_AUDIENCE_REPORT":
                    if (lab.IsReviewActive) lab.StopAudienceReview(true);
                    else if (lab.LastReport == null)
                    {
                        LastNote = "尚未进行试看采样，请先点「开始观众试看」";
                        Refresh();
                        return LastNote;
                    }
                    else
                    {
                        lab.SaveReportJson(lab.LastReport);
                    }
                    SetOpen(true);
                    Refresh();
                    LastNote = lab.LastReport != null && !string.IsNullOrEmpty(lab.LastReport.savedJsonPath)
                        ? "报告已保存：" + System.IO.Path.GetFileName(lab.LastReport.savedJsonPath)
                        : "观众报告已刷新";
                    return LastNote;
                case "ACT_LAB_ADJUST_CAMERA":
                    SetOpen(false);
                    var tools = FindAnyObjectByType<Sp01WorldTools>();
                    if (tools != null && tools.OpenCameraPage())
                        LastNote = "已切至调机位与监视器";
                    else if (FindAnyObjectByType<Sp01WorkspaceHost>() is { } host)
                    {
                        host.SetMode(Sp01WorkspaceHost.Mode.Camera);
                        LastNote = "已打开调机位视图";
                    }
                    else
                    {
                        LastNote = "调机位：请先进入作品沙盘";
                    }
                    return LastNote;
                default:
                    return "实验室：未知命令 " + commandId;
            }
        }

        void Build()
        {
            if (m_Built) return;
            m_Built = true;

            LabFeatureFlags.Load();

            var go = new GameObject("Sp01LabPanel");
            m_Root = go.transform;

            Sp01RailGfx.Plate("Plate", m_Root, new Vector2(kPlateW, kPlateH), SpatialUiKit.Window, 0.008f, SpatialUiKit.CornerWindow);

            var titleGo = new GameObject("Title").transform;
            titleGo.SetParent(m_Root, false);
            titleGo.localPosition = new Vector3(-0.115f, 0.205f, 0f);
            Sp01RailGfx.Label(titleGo, "镜场实验室 · 实验功能与观众试看", 0.45f, 0.044f, Sp01RailGfx.Role.Section, SpatialUiKit.TextPrimary);
            var titleTmp = titleGo.GetComponentInChildren<TextMeshPro>(true);
            if (titleTmp != null) titleTmp.alignment = TextAlignmentOptions.MidlineLeft;

            Sp01RailGfx.Chip(m_Root, "Btn_Close", new Vector3(0.285f, 0.205f, 0f), new Vector2(0.11f, 0.040f),
                "收起", "ACT_LAB_CLOSE", Sp01RailGfx.Role.Control, Sp01RailGfx.Emphasis.Secondary, false, kChipRadiusMm);

            var diagGo = new GameObject("Diag").transform;
            diagGo.SetParent(m_Root, false);
            diagGo.localPosition = new Vector3(0f, 0.146f, 0f);
            Sp01RailGfx.Label(diagGo, "", 0.68f, 0.062f, Sp01RailGfx.Role.Caption, SpatialUiKit.TextSecondary);
            m_DiagLabel = diagGo.GetComponentInChildren<TextMeshPro>(true);
            if (m_DiagLabel != null)
            {
                m_DiagLabel.textWrappingMode = TextWrappingModes.Normal;
                m_DiagLabel.alignment = TextAlignmentOptions.MidlineLeft;
            }

            // Row 1: LabFeatureFlags switches (总宽 4*0.161 + 3*0.012 = 0.680m)
            m_MrLabel = Sp01RailGfx.Chip(m_Root, "Btn_Mr", new Vector3(-0.2595f, 0.080f, 0f), new Vector2(0.161f, 0.044f),
                "MR透视:关", "ACT_LAB_TOGGLE_MR", Sp01RailGfx.Role.Caption, Sp01RailGfx.Emphasis.Secondary, false, kChipRadiusMm).GetComponentInChildren<TextMeshPro>(true);
            m_OnlineLabel = Sp01RailGfx.Chip(m_Root, "Btn_Online", new Vector3(-0.0865f, 0.080f, 0f), new Vector2(0.161f, 0.044f),
                "在线生成:关", "ACT_LAB_TOGGLE_ONLINE", Sp01RailGfx.Role.Caption, Sp01RailGfx.Emphasis.Secondary, false, kChipRadiusMm).GetComponentInChildren<TextMeshPro>(true);
            m_NetFlagLabel = Sp01RailGfx.Chip(m_Root, "Btn_NetFlag", new Vector3(0.0865f, 0.080f, 0f), new Vector2(0.161f, 0.044f),
                "多人联机:关", "ACT_LAB_TOGGLE_MULTIPLAYER", Sp01RailGfx.Role.Caption, Sp01RailGfx.Emphasis.Secondary, false, kChipRadiusMm).GetComponentInChildren<TextMeshPro>(true);
            m_OfflineLabel = Sp01RailGfx.Chip(m_Root, "Btn_Offline", new Vector3(0.2595f, 0.080f, 0f), new Vector2(0.161f, 0.044f),
                "离线规则:关", "ACT_LAB_TOGGLE_OFFLINE", Sp01RailGfx.Role.Caption, Sp01RailGfx.Emphasis.Secondary, false, kChipRadiusMm).GetComponentInChildren<TextMeshPro>(true);

            // Row 2: Audience Lab & Multiplayer shortcut (总宽 3*0.218 + 2*0.013 = 0.680m)
            m_AudBtnLabel = Sp01RailGfx.Chip(m_Root, "Btn_AudStart", new Vector3(-0.231f, 0.018f, 0f), new Vector2(0.218f, 0.046f),
                "开始观众试看", "ACT_LAB_AUDIENCE_START", Sp01RailGfx.Role.Control, Sp01RailGfx.Emphasis.Primary, false, kChipRadiusMm).GetComponentInChildren<TextMeshPro>(true);
            Sp01RailGfx.Chip(m_Root, "Btn_AudReport", new Vector3(0f, 0.018f, 0f), new Vector2(0.218f, 0.046f),
                "导出试看报告", "ACT_LAB_AUDIENCE_REPORT", Sp01RailGfx.Role.Control, Sp01RailGfx.Emphasis.Secondary, false, kChipRadiusMm);
            Sp01RailGfx.Chip(m_Root, "Btn_JumpNet", new Vector3(0.231f, 0.018f, 0f), new Vector2(0.218f, 0.046f),
                "打开联机同场", "ACT_NET_TOGGLE", Sp01RailGfx.Role.Control, Sp01RailGfx.Emphasis.Secondary, false, kChipRadiusMm);

            // Report box (圆角玻璃子卡 18mm，替代尖角方块)
            Sp01RailGfx.Plate("ReportBg", m_Root, new Vector2(0.68f, 0.136f), SpatialUiKit.Card, 0.002f, 18f)
                .localPosition = new Vector3(0f, -0.090f, 0.002f);
            var reportGo = new GameObject("ReportText").transform;
            reportGo.SetParent(m_Root, false);
            reportGo.localPosition = new Vector3(0f, -0.090f, -0.002f);
            Sp01RailGfx.Label(reportGo, "", 0.63f, 0.116f, Sp01RailGfx.Role.Caption, SpatialUiKit.TextPrimary);
            m_ReportLabel = reportGo.GetComponentInChildren<TextMeshPro>(true);
            if (m_ReportLabel != null)
            {
                m_ReportLabel.textWrappingMode = TextWrappingModes.Normal;
                m_ReportLabel.alignment = TextAlignmentOptions.MidlineLeft;
            }

            // Bottom action: Adjust Camera / Retake
            Sp01RailGfx.Chip(m_Root, "Btn_AdjustCam", new Vector3(0f, -0.194f, 0f), new Vector2(0.32f, 0.044f),
                "调机位 / 重拍", "ACT_LAB_ADJUST_CAMERA", Sp01RailGfx.Role.Control, Sp01RailGfx.Emphasis.Secondary, false, kChipRadiusMm);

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

            if (m_MrLabel != null) m_MrLabel.text = "MR透视:" + (LabFeatureFlags.MrLabEnabled ? "开" : "关");
            if (m_OnlineLabel != null) m_OnlineLabel.text = "在线生成:" + (LabFeatureFlags.OnlineGenLabEnabled ? "开" : "关");
            if (m_NetFlagLabel != null) m_NetFlagLabel.text = "多人联机:" + (LabFeatureFlags.MultiplayerLabEnabled ? "开" : "关");
            if (m_OfflineLabel != null) m_OfflineLabel.text = "离线规则:" + (LabFeatureFlags.OfflineDemo ? "开" : "关");

            var lab = FindAnyObjectByType<Sp01AudienceLab>(FindObjectsInactive.Include);
            bool reviewing = lab != null && lab.IsReviewActive;
            if (m_AudBtnLabel != null) m_AudBtnLabel.text = reviewing ? "试看进行中" : "开始观众试看";

            if (m_DiagLabel != null)
            {
                var devices = new List<UnityEngine.XR.InputDevice>();
                UnityEngine.XR.InputDevices.GetDevicesWithCharacteristics(UnityEngine.XR.InputDeviceCharacteristics.EyeTracking, devices);
                string eyeStr = devices.Count > 0 ? "眼动硬件就绪" : "无眼动硬件(头向射线近似)";
                bool hasLlm = !string.IsNullOrWhiteSpace(DeepSeekConfig.Load()?.ApiKey);
                bool hasTripo = !string.IsNullOrWhiteSpace(TripoConfig.Load()?.ApiKey);
                string llmStatus = hasLlm ? "已配置(本地)" : "未配置";
                string tripoStatus = hasTripo ? "已配置(本地)" : "未配置";
                string runtimeStr = ByteDance.PICO.SpatialAdapter.SpatialAdapterRuntime.Instance != null ? "SpatialAdapter在线" : "Editor桌面模式";
                m_DiagLabel.text = $"状态：{runtimeStr} ｜ {eyeStr}\nDeepSeek：{llmStatus} ｜ Tripo：{tripoStatus}";
            }

            if (m_ReportLabel != null)
            {
                var report = lab != null ? lab.LastReport : null;
                if (report == null)
                {
                    m_ReportLabel.text = "《观众试看报告》尚未采样。\n点击「开始观众试看」以 10Hz 采集注视热点并生成热区标牌与改进建议。";
                }
                else
                {
                    var top = new List<string>();
                    for (int i = 0; i < Mathf.Min(3, report.hotspots.Count); i++)
                    {
                        var h = report.hotspots[i];
                        top.Add($"{h.displayName} {(h.attentionShare * 100f):F0}%");
                    }
                    string topLine = top.Count > 0 ? string.Join(" · ", top) : "无命中目标";
                    string suggestion = report.suggestions.Count > 0 ? report.suggestions[0] : "继续优化机位构图";
                    m_ReportLabel.text =
                        $"试看 {report.totalDuration:F1}s（{report.sampleCount} 采样）｜ 主目标 {(report.primaryFocusShare * 100f):F0}%\n" +
                        $"热点排行：{topLine}\n" +
                        $"建议：{suggestion}";
                }
            }
        }

        static Vector3 DesiredPosition(Camera cam, Transform eye)
        {
            bool clampedProxy = Vector3.Distance(eye.position, cam.transform.position) > 0.25f;
            float yOffset = clampedProxy ? -0.13f : 0.01f;
            float fwd = clampedProxy ? 0.88f : 0.82f;
            float side = clampedProxy ? 0f : 0.10f;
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
            m_Root.localScale = Vector3.one * (Application.isMobilePlatform ? 1.32f : 1.0f);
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
