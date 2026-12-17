// V5 产品体验层（Step 4）：
// 1) 双模式：新手「手机傻瓜模式」（默认，隐藏光学/工程术语，极简手机拍视频直觉）
//    ↔ 专业「扛机导演模式」（焦段 24/35/50/85mm、A/B 参数、高度/俯仰/平移数值、主体锁定、越轴遮挡提示、护照与多轨精剪）。
// 2) 三层频率人体工学：高频条（大圆快门 拍/停 + 回看 + 撤销 + 进片场/回沙盘 + 磁吸，热区 >= 视觉 105%）
//    / 中频（弧面画布、手边建模卡、选中才现）/ 低频顶部收起胶囊（模式、AI 模型配置、导出成片与护照、联机实验室、清空密钥/删作品二次确认）。
// 3) 模式切换只改界面可见性与文案，不动工程/镜头/时间线数据，切换不丢任何进度。

using System;
using System.Collections.Generic;
using ShotField.RuntimeUI;
using TMPro;
using UnityEngine;

namespace ShotField.SP01.V5
{
    public enum V5UxMode { Beginner = 0, Pro = 1 }

    public sealed class V5ProductExperience : MonoBehaviour
    {
        const string kModePref = "ShotField.V5.UxMode";
        const float kHotZone = 1.06f;

        public static V5UxMode CurrentMode { get; private set; } = LoadMode();
        public static bool IsProMode => CurrentMode == V5UxMode.Pro;

        static V5UxMode LoadMode()
        {
            return PlayerPrefs.GetInt(kModePref, 0) == 1 ? V5UxMode.Pro : V5UxMode.Beginner;
        }

        public enum ConfirmKind { None, ClearKeys, DeleteProject }

        V5StudioShellBridge m_Shell;
        Transform m_Root, m_HighRoot, m_HighBack, m_PhoneRoot, m_ProRoot, m_TopRoot;
        Transform m_BtnShutter, m_BtnReview, m_BtnUndo, m_BtnSite, m_BtnSnap;
        TextMeshPro m_ShutterLabel, m_ReviewLabel, m_UndoLabel, m_SiteLabel, m_SnapLabel;
        Transform m_PhoneCard, m_ProCard, m_TopCard, m_CanvasWingRoot, m_CanvasWingCard;
        Transform m_PhoneFollow, m_PhoneAi, m_PhoneRetake;
        readonly Transform[] m_MoodChips = new Transform[3];
        TextMeshPro m_ProVerdict, m_ProNumbers;
        readonly Transform[] m_FocalChips = new Transform[4];
        Transform m_ProCamA, m_ProCamB, m_ProLock, m_ProPassport, m_ProCut, m_ProGrab;
        TextMeshPro m_TopInfo, m_ConfirmText, m_TopModeLabel;
        Transform m_ConfirmYes, m_ConfirmCancel;
        Transform m_TopNormal, m_TopConfirm;
        TextMeshPro m_ModeBtnLabel;
        bool m_Built;
        bool m_TopExpanded;
        ConfirmKind m_PendingConfirm = ConfirmKind.None;
        string m_PendingProjectId = "";
        string m_Mood = "";
        bool m_FollowLead;
        float m_NextProRefresh;
        bool m_HaveSide;
        bool m_LastSide;
        bool m_AxisWarn;
        Sp01SpatialChannel m_Channel;
        Sp01ToolRail m_Rail;
        Sp01OnSite m_Site;
        Sp01EditDesk m_Desk;
        Sp01NetworkPanel m_Net;
        Sp01LabPanel m_Lab;
        Sp01AssetPanel m_Assets;
        Sp01ShotRig m_Rig;
        Sp01TakeDirector m_Director;
        Sp01PointerInput m_Pointer;
        Sp01WorldItem m_BigCam;

        static readonly Dictionary<int, Color> BaseLightColor = new Dictionary<int, Color>();
        static readonly Dictionary<int, float> BaseLightIntensity = new Dictionary<int, float>();
        static bool s_HaveAmbient;
        static Color s_BaseAmbient;
        static readonly int[] FocalMm = { 24, 35, 50, 85 };

        public V5UxMode Mode => CurrentMode;
        public bool IsTopExpanded => m_TopExpanded;
        public bool IsModelPanelOpen => ModelPanel != null && ModelPanel.IsOpen;
        public bool IsModalOpen => m_TopExpanded || IsModelPanelOpen;
        public ConfirmKind PendingConfirm => m_PendingConfirm;
        public string Mood => m_Mood;
        public bool FollowingLead => m_FollowLead;
        public string LastNote { get; private set; } = "V5：待运行";
        public V5ModelConfigPanel ModelPanel { get; private set; }
        public Transform HighFreqRoot => m_HighRoot;
        public Transform PhoneRoot => m_PhoneRoot;
        public Transform ProRoot => m_ProRoot;
        public Transform TopRoot => m_TopRoot;
        public Transform TopCard => m_TopCard;
        public Transform CanvasWingRoot => m_CanvasWingRoot;
        public Transform ShutterRoot => m_BtnShutter;

        public void Build(V5StudioShellBridge shell)
        {
            if (m_Built) return;
            m_Shell = shell;
            var rootGo = new GameObject("[V5ProductExperience]");
            rootGo.transform.SetParent(transform, false);
            m_Root = rootGo.transform;
            ModelPanel = gameObject.AddComponent<V5ModelConfigPanel>();
            ModelPanel.Build(shell);
            BuildHighFreq();
            BuildPhone();
            BuildPro();
            BuildTop();
            BuildCanvasWing();
            m_Built = true;
        }

        void RefreshOwners()
        {
            if (m_Channel == null) m_Channel = FindAnyObjectByType<Sp01SpatialChannel>();
            if (m_Rail == null) m_Rail = FindAnyObjectByType<Sp01ToolRail>();
            if (m_Site == null) m_Site = FindAnyObjectByType<Sp01OnSite>();
            if (m_Desk == null) m_Desk = FindAnyObjectByType<Sp01EditDesk>(FindObjectsInactive.Include);
            if (m_Net == null) m_Net = FindAnyObjectByType<Sp01NetworkPanel>(FindObjectsInactive.Include);
            if (m_Lab == null) m_Lab = FindAnyObjectByType<Sp01LabPanel>(FindObjectsInactive.Include);
            if (m_Assets == null) m_Assets = FindAnyObjectByType<Sp01AssetPanel>(FindObjectsInactive.Include);
            if (m_Rig == null) m_Rig = FindAnyObjectByType<Sp01ShotRig>();
            if (m_Director == null) m_Director = FindAnyObjectByType<Sp01TakeDirector>();
            if (m_Pointer == null) m_Pointer = FindAnyObjectByType<Sp01PointerInput>();
        }

        static Transform AddChip(Transform parent, string name, string text, string id, float x, float y, float w, float h, bool primary = false, bool hotZone = true)
        {
            var chip = V5SpatialKit.AddChip(parent, name, new Vector3(x, y, 0f), new Vector2(w, h), text, id, primary);
            if (chip != null && hotZone) EnlargeHotZone(chip, kHotZone);
            return chip;
        }

        static void EnlargeHotZone(Transform t, float factor)
        {
            if (t == null) return;
            var bc = t.GetComponent<BoxCollider>();
            if (bc == null) bc = t.GetComponentInChildren<BoxCollider>(true);
            if (bc == null) return;
            bc.size = new Vector3(bc.size.x * factor, bc.size.y * factor, bc.size.z);
        }

        static void SetLabel(TextMeshPro tmp, string text)
        {
            if (tmp != null && tmp.text != text) tmp.text = text;
        }

        static void SelectChip(Transform chip, bool selected)
        {
            if (chip == null) return;
            var st = chip.GetComponent<Sp01ChipState>();
            if (st != null) st.selected = selected;
        }

        void BuildHighFreq()
        {
            var go = new GameObject("[V5HighFreqBar]");
            go.transform.SetParent(m_Root, false);
            m_HighRoot = go.transform;
            m_HighBack = V5SpatialKit.CreateCard(m_HighRoot, "Back", "", new Vector2(0.60f, 0.076f),
                new Color32(24, 27, 32, 238), false, SpatialUiKit.CornerCard);
            m_BtnReview = AddChip(m_HighRoot, "Btn_Review", "回看", "ACT_V5_HF_REVIEW", -0.2425f, 0f, 0.085f, 0.048f);
            m_BtnUndo = AddChip(m_HighRoot, "Btn_Undo", "撤销", "ACT_V5_HF_UNDO", -0.1485f, 0f, 0.075f, 0.048f);
            m_BtnSite = AddChip(m_HighRoot, "Btn_Site", "进片场", "ACT_V5_HF_SITE", -0.0395f, 0f, 0.115f, 0.048f);
            m_BtnSnap = AddChip(m_HighRoot, "Btn_Snap", "磁吸·贴地", "ACT_V5_HF_SNAP", 0.0845f, 0f, 0.105f, 0.048f);
            m_BtnShutter = V5SpatialKit.CreateCard(m_HighRoot, "Shutter", "ACT_V5_HF_REC",
                new Vector2(0.106f, 0.106f), V5SpatialKit.Gold, true, 60f);
            m_BtnShutter.localPosition = new Vector3(0.225f, 0f, 0f);
            var sbc = m_BtnShutter.GetComponent<BoxCollider>();
            if (sbc != null) sbc.size = new Vector3(0.106f * 1.09f, 0.106f * 1.09f, 0.012f);
            var sh = V5SpatialKit.AddLabel(m_BtnShutter, "T", "拍", 0.076f, 0.054f, 58f,
                new Color32(24, 20, 12, 255), TextAlignmentOptions.Center, 0f, 0f);
            m_ShutterLabel = sh != null ? sh.GetComponentInChildren<TextMeshPro>(true) : null;
            m_ReviewLabel = V5SpatialKit.LabelOf(m_BtnReview);
            m_UndoLabel = V5SpatialKit.LabelOf(m_BtnUndo);
            m_SiteLabel = V5SpatialKit.LabelOf(m_BtnSite);
            m_SnapLabel = V5SpatialKit.LabelOf(m_BtnSnap);
            V5SpatialKit.SetLayer(m_HighRoot.gameObject, 5);
            V5SpatialKit.EnsureDeviceRegistered(m_HighRoot.gameObject);
        }

        void BuildPhone()
        {
            var rootGo = new GameObject("[V5PhonePanel]");
            rootGo.transform.SetParent(m_Root, false);
            m_PhoneRoot = rootGo.transform;
            m_PhoneCard = V5SpatialKit.CreateCard(m_PhoneRoot, "Card", "", new Vector2(0.32f, 0.20f),
                new Color32(28, 31, 37, 244), false, SpatialUiKit.CornerCard);
            V5SpatialKit.AddLabel(m_PhoneCard, "Hint", "手机拍故事 · 一键上手", 0.29f, 0.028f, 24f,
                V5SpatialKit.GoldSoft, TextAlignmentOptions.Left, 0f, 0.077f);
            m_PhoneFollow = AddChip(m_PhoneCard, "Btn_Follow", "跟拍主角", "ACT_V5_PH_FOLLOW", -0.076f, 0.046f, 0.140f, 0.042f);
            m_PhoneAi = AddChip(m_PhoneCard, "Btn_AiCut", "AI 帮我剪", "ACT_V5_PH_AICUT", 0.076f, 0.046f, 0.140f, 0.042f, true);
            m_MoodChips[0] = AddChip(m_PhoneCard, "Btn_Rain", "雨夜", "ACT_V5_PH_MOOD_0", -0.100f, 0.000f, 0.088f, 0.038f);
            m_MoodChips[1] = AddChip(m_PhoneCard, "Btn_Warm", "暖阳", "ACT_V5_PH_MOOD_1", 0f, 0.000f, 0.088f, 0.038f);
            m_MoodChips[2] = AddChip(m_PhoneCard, "Btn_Mystery", "悬疑", "ACT_V5_PH_MOOD_2", 0.100f, 0.000f, 0.088f, 0.038f);
            m_PhoneRetake = AddChip(m_PhoneCard, "Btn_Retake", "帮我改这一镜", "ACT_V5_PH_RETAKE", 0f, -0.050f, 0.292f, 0.042f);
            V5SpatialKit.SetLayer(m_PhoneRoot.gameObject, 5);
            V5SpatialKit.EnsureDeviceRegistered(m_PhoneRoot.gameObject);
        }

        void BuildPro()
        {
            var rootGo = new GameObject("[V5ProPanel]");
            rootGo.transform.SetParent(m_Root, false);
            m_ProRoot = rootGo.transform;
            m_ProCard = V5SpatialKit.CreateCard(m_ProRoot, "Card", "", new Vector2(0.54f, 0.40f),
                new Color32(27, 30, 36, 247), false, SpatialUiKit.CornerCard);
            V5SpatialKit.AddLabel(m_ProCard, "Title", "专业扛机", 0.30f, 0.042f, 38f,
                V5SpatialKit.GoldSoft, TextAlignmentOptions.Left, -0.10f, 0.166f);
            m_ProVerdict = V5SpatialKit.AddLabel(m_ProCard, "Verdict", "越轴/遮挡：正常", 0.50f, 0.028f, 22f,
                V5SpatialKit.TextSoft, TextAlignmentOptions.Left, 0f, 0.134f).GetComponentInChildren<TextMeshPro>(true);
            m_ProNumbers = V5SpatialKit.AddLabel(m_ProCard, "Numbers", "A · 高 0.00m · 俯仰 0° · 平移 0° · 焦段 35mm",
                0.50f, 0.026f, 21f, SpatialUiKit.TextPrimary, TextAlignmentOptions.Left, 0f, 0.104f).GetComponentInChildren<TextMeshPro>(true);

            m_FocalChips[0] = AddChip(m_ProCard, "Focal24", "24mm", "ACT_V5_PRO_FOCAL_24", -0.183f, 0.052f, 0.114f, 0.040f);
            m_FocalChips[1] = AddChip(m_ProCard, "Focal35", "35mm", "ACT_V5_PRO_FOCAL_35", -0.061f, 0.052f, 0.114f, 0.040f);
            m_FocalChips[2] = AddChip(m_ProCard, "Focal50", "50mm", "ACT_V5_PRO_FOCAL_50", 0.061f, 0.052f, 0.114f, 0.040f);
            m_FocalChips[3] = AddChip(m_ProCard, "Focal85", "85mm", "ACT_V5_PRO_FOCAL_85", 0.183f, 0.052f, 0.114f, 0.040f);
            m_ProCamA = AddChip(m_ProCard, "CamA", "机位 A", "ACT_V5_PRO_CAM_A", -0.167f, -0.002f, 0.160f, 0.042f);
            m_ProCamB = AddChip(m_ProCard, "CamB", "机位 B", "ACT_V5_PRO_CAM_B", 0f, -0.002f, 0.160f, 0.042f);
            m_ProLock = AddChip(m_ProCard, "Lock", "锁定主体", "ACT_V5_PRO_LOCK", 0.167f, -0.002f, 0.160f, 0.042f);

            AddChip(m_ProCard, "Up", "升", "ACT_V5_PRO_UP", -0.213f, -0.056f, 0.075f, 0.038f);
            AddChip(m_ProCard, "Down", "降", "ACT_V5_PRO_DOWN", -0.127f, -0.056f, 0.075f, 0.038f);
            AddChip(m_ProCard, "PitchUp", "仰", "ACT_V5_PRO_PITCH_UP", -0.041f, -0.056f, 0.075f, 0.038f);
            AddChip(m_ProCard, "PitchDown", "俯", "ACT_V5_PRO_PITCH_DOWN", 0.045f, -0.056f, 0.075f, 0.038f);
            AddChip(m_ProCard, "Left", "左", "ACT_V5_PRO_LEFT", 0.131f, -0.056f, 0.075f, 0.038f);
            AddChip(m_ProCard, "Right", "右", "ACT_V5_PRO_RIGHT", 0.217f, -0.056f, 0.075f, 0.038f);
            m_ProPassport = AddChip(m_ProCard, "Passport", "护照详情", "ACT_V5_PRO_PASSPORT", -0.167f, -0.118f, 0.160f, 0.042f);
            m_ProCut = AddChip(m_ProCard, "Cut", "多轨精剪", "ACT_V5_PRO_CUT", 0f, -0.118f, 0.160f, 0.042f);
            m_ProGrab = AddChip(m_ProCard, "GrabCam", "大摄影机", "ACT_V5_PRO_GRAB", 0.167f, -0.118f, 0.160f, 0.042f);
            V5SpatialKit.SetLayer(m_ProRoot.gameObject, 5);
            V5SpatialKit.EnsureDeviceRegistered(m_ProRoot.gameObject);
        }

        void BuildTop()
        {
            var rootGo = new GameObject("[V5TopMenu]");
            rootGo.transform.SetParent(m_Root, false);
            m_TopRoot = rootGo.transform;
            var capsule = V5SpatialKit.CreateCard(m_TopRoot, "Capsule", "ACT_V5_TOP", new Vector2(0.105f, 0.048f),
                V5SpatialKit.CardDark, true, SpatialUiKit.CornerControl);
            capsule.localPosition = Vector3.zero;
            V5SpatialKit.AddLabel(capsule, "T", "设置", 0.09f, 0.036f, 30f, SpatialUiKit.TextPrimary,
                TextAlignmentOptions.Center, 0f, 0f);
            m_TopCard = V5SpatialKit.CreateCard(m_TopRoot, "Panel", "", new Vector2(0.30f, 0.21f),
                new Color32(26, 29, 35, 246), false, SpatialUiKit.CornerCard);
            m_TopCard.localPosition = new Vector3(0f, -0.14f, 0f);
            m_TopInfo = V5SpatialKit.AddLabel(m_TopCard, "Info", "当前：新手模式", 0.27f, 0.030f, 25f,
                V5SpatialKit.GoldSoft, TextAlignmentOptions.Left, 0f, 0.076f).GetComponentInChildren<TextMeshPro>(true);
            m_TopNormal = new GameObject("NormalRows").transform;
            m_TopNormal.SetParent(m_TopCard, false);

            var mode = AddChip(m_TopNormal, "Btn_Mode", "新手 / 专业", "ACT_V5_LF_MODE", -0.070f, 0.032f, 0.132f, 0.040f, false, false);
            m_ModeBtnLabel = V5SpatialKit.LabelOf(mode);
            AddChip(m_TopNormal, "Btn_ModelCfg", "AI 模型配置", "ACT_V5_LF_MODELCFG", 0.070f, 0.032f, 0.132f, 0.040f, false, false);
            AddChip(m_TopNormal, "Btn_Export", "导出成片与护照", "ACT_V5_LF_EXPORT", -0.070f, -0.014f, 0.132f, 0.040f, false, false);
            AddChip(m_TopNormal, "Btn_NetLab", "联机 / 实验室", "ACT_V5_LF_NETLAB", 0.070f, -0.014f, 0.132f, 0.040f, false, false);
            AddChip(m_TopNormal, "Btn_ClearKeys", "清空密钥", "ACT_V5_LF_REQ_CLEARKEYS", -0.070f, -0.060f, 0.132f, 0.040f, false, false);
            AddChip(m_TopNormal, "Btn_DelProj", "删作品", "ACT_V5_LF_REQ_DELPROJ", 0.070f, -0.060f, 0.132f, 0.040f, false, false);

            var confirm = new GameObject("ConfirmRows").transform;
            confirm.SetParent(m_TopCard, false);
            m_TopConfirm = confirm;
            m_ConfirmText = V5SpatialKit.AddLabel(confirm, "Text", "确认清空密钥？", 0.27f, 0.036f, 26f,
                SpatialUiKit.TextPrimary, TextAlignmentOptions.Center, 0f, 0.022f).GetComponentInChildren<TextMeshPro>(true);
            m_ConfirmYes = AddChip(confirm, "Btn_Yes", "确认清空", "ACT_V5_LF_CONFIRM", -0.068f, -0.042f, 0.128f, 0.042f, false, false);
            m_ConfirmCancel = AddChip(confirm, "Btn_Cancel", "取消", "ACT_V5_LF_CANCEL", 0.068f, -0.042f, 0.128f, 0.042f, false, false);
            confirm.gameObject.SetActive(false);
            m_TopCard.gameObject.SetActive(false);
            V5SpatialKit.SetLayer(m_TopRoot.gameObject, 5);
            V5SpatialKit.EnsureDeviceRegistered(m_TopRoot.gameObject);
        }

        void BuildCanvasWing()
        {
            var rootGo = new GameObject("[V5CanvasWing]");
            rootGo.transform.SetParent(m_Root, false);
            m_CanvasWingRoot = rootGo.transform;
            m_CanvasWingCard = V5SpatialKit.CreateCard(m_CanvasWingRoot, "Card", "", new Vector2(0.26f, 0.20f),
                new Color32(27, 30, 36, 245), false, SpatialUiKit.CornerCard);
            V5SpatialKit.AddLabel(m_CanvasWingCard, "Hint", "画布 · 机位", 0.23f, 0.030f, 24f,
                V5SpatialKit.GoldSoft, TextAlignmentOptions.Left, 0f, 0.070f);
            AddChip(m_CanvasWingCard, "Btn_Cam", "机位 A/B", "ACT_V5_CW_CAM", 0f, 0.034f, 0.22f, 0.040f);
            AddChip(m_CanvasWingCard, "Btn_Cut", "AI 帮我剪", "ACT_V5_CW_CUT", 0f, -0.016f, 0.22f, 0.040f, true);
            AddChip(m_CanvasWingCard, "Btn_Retake", "帮我改这一镜", "ACT_V5_CW_RETAKE", 0f, -0.066f, 0.22f, 0.040f);
            V5SpatialKit.SetLayer(m_CanvasWingRoot.gameObject, 5);
            V5SpatialKit.EnsureDeviceRegistered(m_CanvasWingRoot.gameObject);
            m_CanvasWingRoot.gameObject.SetActive(false);
        }

        void Update()
        {
            if (!m_Built) return;
            RefreshOwners();
            bool recording = Sp01ToolRail.Recording;
            bool inside = m_Site != null && m_Site.Inside;
            bool modalPanel = (m_Desk != null && m_Desk.IsOpen) || (m_Net != null && m_Net.IsOpen)
                              || (m_Lab != null && m_Lab.IsOpen) || (m_Assets != null && m_Assets.Requested);
            bool ready = Sp01Root.Instance != null && Camera.main != null && !Sp01Projects.Home
                         && Sp01Session.Layout != Sp01WorkspaceHost.Mode.Review
                         && !Sp01ExportBridge.FilmBusy && !Sp01CaptureIsolation.Suppressed
                         && !Sp01AudienceLab.ActiveReviewing && !modalPanel;

            if (!ready)
            {
                Show(m_HighRoot, false); Show(m_PhoneRoot, false); Show(m_ProRoot, false); Show(m_TopRoot, false);
                Show(m_CanvasWingRoot, false);
                if (ModelPanel != null) ModelPanel.SetVisible(false);
                return;
            }
            if (ModelPanel != null && ModelPanel.IsOpen)
            {
                Show(m_HighRoot, false); Show(m_PhoneRoot, false); Show(m_ProRoot, false); Show(m_TopRoot, false);
                Show(m_CanvasWingRoot, false);
                ModelPanel.SetVisible(true);
                return;
            }
            if (ModelPanel != null) ModelPanel.SetVisible(false);

            bool hideNonEssential = recording || inside;
            if (recording)
            {
                // 开拍中只保留大圆快门（红/金「停」），隐藏其余按钮防遮挡。
                Show(m_HighRoot, true);
                ShowOthersActive(false);
                Show(m_HighBack != null ? m_HighBack : null, false);
                Show(m_BtnReview, false); Show(m_BtnUndo, false); Show(m_BtnSite, false); Show(m_BtnSnap, false);
                Show(m_BtnShutter, true);
                Show(m_PhoneRoot, false); Show(m_ProRoot, false); Show(m_TopRoot, false);
                Show(m_CanvasWingRoot, false);
                RefreshShutterAndLabels(recording, inside);
                Place(m_HighRoot, 0.98f, 0f, -0.25f);
                return;
            }
            if (inside)
            {
                Show(m_HighRoot, true);
                Show(m_HighBack != null ? m_HighBack : null, true);
                Show(m_BtnReview, true); Show(m_BtnUndo, true); Show(m_BtnSite, true); Show(m_BtnSnap, true);
                Show(m_BtnShutter, true);
                Show(m_PhoneRoot, false); Show(m_ProRoot, false); Show(m_TopRoot, false);
                Show(m_CanvasWingRoot, false);
                RefreshShutterAndLabels(recording, inside);
                Place(m_HighRoot, 0.98f, 0f, -0.25f);
                return;
            }
            // 沙盘常规模式
            bool beginner = CurrentMode == V5UxMode.Beginner;
            HideLegacyRail(true);
            Show(m_HighRoot, true);
            Show(m_HighBack != null ? m_HighBack : null, true);
            Show(m_BtnReview, true); Show(m_BtnUndo, true); Show(m_BtnSite, true); Show(m_BtnSnap, true);
            Show(m_BtnShutter, true);
            Show(m_PhoneRoot, beginner);
            Show(m_ProRoot, !beginner);
            Show(m_TopRoot, true);
            Show(m_TopCard, m_TopExpanded);
            bool wing = m_Shell != null && m_Shell.Canvas != null && m_Shell.Canvas.IsOpen
                        && !(m_Shell.Inspector != null && m_Shell.Inspector.Visible) && !m_TopExpanded;
            Show(m_CanvasWingRoot, wing);
            if (wing) Place(m_CanvasWingRoot, 0.98f, 0.40f, 0.06f);
            RefreshShutterAndLabels(recording, inside);
            RefreshPhoneState();
            RefreshTopState();
            if (!beginner) RefreshProReadout(false);
            Place(m_HighRoot, 0.98f, 0f, -0.25f);
            Place(m_PhoneRoot, 1.00f, -0.31f, -0.06f);
            Place(m_ProRoot, 1.00f, -0.30f, -0.02f);
            var capsule = m_TopRoot != null ? m_TopRoot.Find("Capsule") : null;
            if (capsule != null) Place(capsule, 0.88f, 0.36f, 0.28f);
            if (m_TopCard != null && m_TopCard.gameObject.activeSelf) Place(m_TopCard, 0.90f, 0.31f, 0.12f);
            // 顶层设置/模型确认时收掉腕表菜单，避免叠层
            if (m_Shell != null && m_Shell.Wrist != null) m_Shell.Wrist.SetVisible(!m_TopExpanded && !IsModelPanelOpen);
        }

        void ShowOthersActive(bool visible)
        {
            Show(m_PhoneRoot, visible); Show(m_ProRoot, visible); Show(m_TopRoot, visible);
        }

        static void Show(Transform t, bool active)
        {
            if (t != null && t.gameObject.activeSelf != active) t.gameObject.SetActive(active);
        }

        void HideLegacyRail(bool hide)
        {
            if (m_Rail == null) return;
            if (hide && m_Rail.Visible) m_Rail.SetVisible(false);
        }

        void RefreshShutterAndLabels(bool recording, bool inside)
        {
            SetLabel(m_ShutterLabel, recording ? "停" : "拍");
            if (m_BtnShutter != null)
                V5SpatialKit.SetCardColor(m_BtnShutter, recording ? SpatialUiKit.Recording : V5SpatialKit.Gold);
            if (m_ShutterLabel != null)
                m_ShutterLabel.color = recording ? new Color(1f, 0.96f, 0.9f, 1f) : new Color32(24, 20, 12, 255);
            SetLabel(m_ReviewLabel, "回看");
            SetLabel(m_UndoLabel, "撤销");
            SetLabel(m_SiteLabel, inside ? "回沙盘" : "进片场");
            string s = m_Shell != null ? m_Shell.SnapMode.ToString() : "Ground";
            SetLabel(m_SnapLabel, "磁吸·" + (s == "Grid" ? "网格" : s == "Surface" ? "贴面" : "贴地"));
        }

        void RefreshPhoneState()
        {
            int moodIdx = m_Mood == "Rain" ? 0 : m_Mood == "Warm" ? 1 : m_Mood == "Mystery" ? 2 : -1;
            for (int i = 0; i < 3; i++) SelectChip(m_MoodChips[i], i == moodIdx);
            SetLabel(V5SpatialKit.LabelOf(m_PhoneFollow), m_FollowLead ? "已跟拍" : "跟拍主角");
        }

        void RefreshTopState()
        {
            SetLabel(m_TopInfo, CurrentMode == V5UxMode.Pro ? "当前：专业扛机模式" : "当前：手机新手模式");
            SetLabel(m_ModeBtnLabel, CurrentMode == V5UxMode.Pro ? "切到新手" : "切到专业");
            bool pending = m_PendingConfirm != ConfirmKind.None;
            if (m_TopNormal != null) m_TopNormal.gameObject.SetActive(!pending);
            if (m_TopConfirm != null) m_TopConfirm.gameObject.SetActive(pending);
            if (pending)
            {
                SetLabel(m_ConfirmText, m_PendingConfirm == ConfirmKind.ClearKeys ? "确认清空本机模型密钥？" : "确认删除当前作品？");
                SetLabel(m_ConfirmText, m_PendingConfirm == ConfirmKind.DeleteProject ? "确认删除当前作品？" : "确认清空本机模型密钥？");
                SetLabel(V5SpatialKit.LabelOf(m_ConfirmYes), m_PendingConfirm == ConfirmKind.DeleteProject ? "确认删除" : "确认清空");
            }
        }

        void Place(Transform root, float fwd, float right, float up)
        {
            if (root == null) return;
            var cam = Camera.main;
            if (cam == null) return;
            Transform basis = Application.isMobilePlatform ? (V5SpatialKit.Head(cam) ?? cam.transform) : cam.transform;
            Vector3 pos = basis.position + basis.forward * fwd + basis.right * right + basis.up * up;
            if (Application.isMobilePlatform) pos = Sp01UiAnchor.Clamp(pos, 0.10f);
            if (root.parent == m_TopRoot)
                root.localPosition = new Vector3(0f, root.name == "Capsule" ? 0f : -0.14f, 0f);
            else
            {
                root.position = pos;
                root.rotation = Quaternion.LookRotation(pos - basis.position, basis.up);
                root.localScale = Vector3.one;
            }
            if (root == m_TopCard || root.name == "Capsule")
            {
                // 胶囊与设置面板按相机位姿摆放，面板挂在胶囊下方保持紧凑
                Vector3 p2 = basis.position + basis.forward * fwd + basis.right * right + basis.up * up;
                root.position = p2;
                root.rotation = Quaternion.LookRotation(p2 - basis.position, basis.up);
                root.localScale = Vector3.one;
            }
        }

        public string HandleCommand(string cmd)
        {
            if (!m_Built) return "V5：未就绪";
            if (cmd == "ACT_V5_MC" ) return Feedback(ModelPanel != null ? ModelPanel.Toggle() : "模型配置：未就绪");
            if (cmd.StartsWith("ACT_V5_MC_", StringComparison.Ordinal))
                return Feedback(ModelPanel != null ? ModelPanel.HandleCommand(cmd) : "模型配置：未就绪");
            if (cmd == "ACT_V5_TOP")
            {
                m_TopExpanded = !m_TopExpanded;
                if (!m_TopExpanded) m_PendingConfirm = ConfirmKind.None;
                return Feedback(m_TopExpanded ? "设置：已展开" : "设置：已收起");
            }
            if (cmd == "ACT_V5_LF_MODE") return Feedback(ToggleMode());
            if (cmd == "ACT_V5_LF_MODELCFG")
            {
                m_TopExpanded = false;
                if (ModelPanel != null) { ModelPanel.Open(); return Feedback("模型配置：已打开 · " + V5ModelSlots.StatusSummary()); }
                return Feedback("模型配置：未就绪");
            }
            if (cmd == "ACT_V5_LF_EXPORT") return Feedback(ExportFilmAndPassport());
            if (cmd == "ACT_V5_LF_NETLAB")
            {
                string r = Sp01CommandMap.Route("ACT_LAB_OPEN");
                return Feedback("联机 / 实验室：" + r);
            }
            if (cmd == "ACT_V5_LF_REQ_CLEARKEYS")
            {
                m_PendingConfirm = ConfirmKind.ClearKeys;
                RefreshTopState();
                return Feedback("请二次确认：清空本机模型密钥？（不会影响作品）");
            }
            if (cmd == "ACT_V5_LF_REQ_DELPROJ")
            {
                m_PendingConfirm = ConfirmKind.DeleteProject;
                m_PendingProjectId = Sp01Projects.CurrentId;
                RefreshTopState();
                return Feedback("请二次确认：删除当前作品？");
            }
            if (cmd == "ACT_V5_LF_CONFIRM") return Feedback(ConfirmPending());
            if (cmd == "ACT_V5_LF_CANCEL")
            {
                m_PendingConfirm = ConfirmKind.None;
                RefreshTopState();
                return Feedback("已取消");
            }
            if (cmd.StartsWith("ACT_V5_HF_", StringComparison.Ordinal)) return Feedback(HandleHighFreq(cmd));
            if (cmd.StartsWith("ACT_V5_PH_", StringComparison.Ordinal)) return Feedback(HandlePhone(cmd));
            if (cmd.StartsWith("ACT_V5_PRO_", StringComparison.Ordinal)) return Feedback(HandlePro(cmd));
            if (cmd.StartsWith("ACT_V5_CW_", StringComparison.Ordinal)) return Feedback(HandleCanvasWing(cmd));
            return Feedback("V5：未知操作 " + cmd);
        }

        string Feedback(string msg)
        {
            LastNote = msg ?? "";
            if (m_Channel == null) m_Channel = FindAnyObjectByType<Sp01SpatialChannel>();
            if (m_Channel != null) m_Channel.FeedbackText = LastNote;
            Debug.Log("[V5STEP4] " + LastNote);
            return LastNote;
        }

        public string ToggleMode()
        {
            SetMode(CurrentMode == V5UxMode.Beginner ? V5UxMode.Pro : V5UxMode.Beginner);
            return CurrentMode == V5UxMode.Pro ? "已切换：专业扛机模式" : "已切换：手机新手模式";
        }

        public void SetMode(V5UxMode mode)
        {
            CurrentMode = mode;
            PlayerPrefs.SetInt(kModePref, mode == V5UxMode.Pro ? 1 : 0);
            PlayerPrefs.Save();
            if (mode == V5UxMode.Beginner)
            {
                m_TopExpanded = false;
                m_PendingConfirm = ConfirmKind.None;
            }
        }

        public string ConfirmPending()
        {
            if (m_PendingConfirm == ConfirmKind.ClearKeys)
            {
                int n = V5ModelSlots.ClearAllKeys();
                m_PendingConfirm = ConfirmKind.None;
                RefreshTopState();
                if (ModelPanel != null && ModelPanel.IsOpen) ModelPanel.Open();
                return "已清空本机模型密钥 " + n + " 项";
            }
            if (m_PendingConfirm == ConfirmKind.DeleteProject)
            {
                string proj = !string.IsNullOrEmpty(m_PendingProjectId) ? m_PendingProjectId : Sp01Projects.CurrentId;
                m_PendingConfirm = ConfirmKind.None;
                if (string.IsNullOrEmpty(proj)) return "删作品：没有当前作品";
                string r = Sp01Projects.Archive(proj);
                Sp01Projects.Open("home");
                return "删作品：" + r + "，已回到首页";
            }
            return "没有待确认操作";
        }

        string HandleHighFreq(string cmd)
        {
            if (m_Channel == null) m_Channel = FindAnyObjectByType<Sp01SpatialChannel>();
            switch (cmd)
            {
                case "ACT_V5_HF_REC":
                    if (m_Channel == null) return "拍摄：片场控制器未就绪";
                    bool wasRec = Sp01ToolRail.Recording;
                    m_Channel.HandleActionTap(wasRec ? "ACT_STOP" : "ACT_START");
                    return wasRec ? "拍摄：已停止" : "拍摄：已开拍";
                case "ACT_V5_HF_REVIEW":
                    if (m_Channel == null) return "回看：片场控制器未就绪";
                    m_Channel.HandleActionTap("ACT_REPLAY");
                    return "回看：已打开回看";
                case "ACT_V5_HF_UNDO":
                    string d = m_Shell != null ? m_Shell.UndoLastStep() : "撤销：未就绪";
                    if (m_Channel != null && (d.Contains("无可撤") || d.Contains("空")))
                    {
                        m_Channel.HandleActionTap("ACT_UNDO");
                        d = "撤销：已执行";
                    }
                    return d;
                case "ACT_V5_HF_SITE":
                    if (m_Site == null) m_Site = FindAnyObjectByType<Sp01OnSite>();
                    if (m_Site == null) return "片场：控制器未就绪";
                    m_Site.Toggle();
                    return m_Site.Inside ? "已进入 1:1 片场" : "已回到 1:20 沙盘";
                case "ACT_V5_HF_SNAP":
                    var next = (V5SnapLevel)(((int)m_Shell.SnapMode + 1) % 3);
                    m_Shell.SetSnapMode(next);
                    if (m_Shell.Inspector != null && m_Shell.Inspector.Target != null) m_Shell.Inspector.Target.ApplySnap(next);
                    return "磁吸：" + (next == V5SnapLevel.Grid ? "网格" : next == V5SnapLevel.Surface ? "贴面" : "贴地");
            }
            return "高频：未知操作 " + cmd;
        }

        string HandleCanvasWing(string cmd)
        {
            if (m_Rig == null) m_Rig = FindAnyObjectByType<Sp01ShotRig>();
            if (m_Director == null) m_Director = FindAnyObjectByType<Sp01TakeDirector>();
            switch (cmd)
            {
                case "ACT_V5_CW_CAM":
                    if (m_Rig == null || m_Director == null) return "画布机位：未就绪";
                    string other = m_Rig.ActiveCamera == "A" ? "B" : "A";
                    return SwitchCamera(other);
                case "ACT_V5_CW_CUT": return PhoneAiCut();
                case "ACT_V5_CW_RETAKE": return PhoneRetake();
            }
            return "画布侧翼：未知操作 " + cmd;
        }

        string HandlePhone(string cmd)
        {
            switch (cmd)
            {
                case "ACT_V5_PH_FOLLOW": return ToggleFollowLead();
                case "ACT_V5_PH_MOOD_0": return ApplyMood("Rain", "雨夜");
                case "ACT_V5_PH_MOOD_1": return ApplyMood("Warm", "暖阳");
                case "ACT_V5_PH_MOOD_2": return ApplyMood("Mystery", "悬疑");
                case "ACT_V5_PH_AICUT": return PhoneAiCut();
                case "ACT_V5_PH_RETAKE": return PhoneRetake();
            }
            return "手机模式：未知操作 " + cmd;
        }

        Transform FindFollowTarget()
        {
            var actor = Sp01EntityRegistry.FindLeadActor();
            if (actor != null) return actor;
            var items = FindObjectsByType<Sp01WorldItem>(FindObjectsInactive.Exclude);
            for (int i = 0; i < items.Length; i++)
            {
                var it = items[i];
                if (it == null) continue;
                string src = it.Source ?? "";
                if (src == "actor" || src == "extra" || src == "character" || src == "hero" || src.Contains("actor"))
                    return it.transform;
            }
            return items.Length > 0 ? items[0].transform : null;
        }

        string ToggleFollowLead()
        {
            var actor = FindFollowTarget();
            var items = FindObjectsByType<Sp01CameraItem>(FindObjectsInactive.Exclude);
            if (actor != null && items.Length > 0 && items[0] != null)
            {
                items[0].ToggleFollow(actor);
                m_FollowLead = !m_FollowLead;
                return m_FollowLead ? "跟拍：已跟拍主角" : "跟拍：已停止跟拍";
            }
            if (m_Rig == null) m_Rig = FindAnyObjectByType<Sp01ShotRig>();
            if (m_Director == null) m_Director = FindAnyObjectByType<Sp01TakeDirector>();
            if (m_Rig == null || m_Director == null) return "跟拍：机位控制器未就绪";
            string cam = m_Rig.ActiveCamera;
            if (!m_FollowLead)
            {
                if (m_Rig.IsFreeLook(cam)) m_Director.Adjust("lock", cam);
                m_FollowLead = true;
                return "跟拍：已跟拍主角（镜头锁定主角）";
            }
            if (!m_Rig.IsFreeLook(cam)) m_Director.Adjust("lock", cam);
            m_FollowLead = false;
            return "跟拍：已停止跟拍";
        }

        string ApplyMood(string key, string label)
        {
            if (!s_HaveAmbient) { s_BaseAmbient = RenderSettings.ambientLight; s_HaveAmbient = true; }
            Color tint; float factor; Color ambient;
            if (key == "Warm") { tint = new Color(1f, 0.82f, 0.60f); factor = 1.18f; ambient = new Color(0.38f, 0.30f, 0.22f); }
            else if (key == "Mystery") { tint = new Color(0.56f, 0.78f, 0.80f); factor = 0.70f; ambient = new Color(0.18f, 0.24f, 0.26f); }
            else { tint = new Color(0.60f, 0.72f, 0.96f); factor = 0.82f; ambient = new Color(0.20f, 0.26f, 0.38f); }
            var lights = FindObjectsByType<Light>(FindObjectsInactive.Exclude);
            int changed = 0;
            for (int i = 0; i < lights.Length; i++)
            {
                var l = lights[i];
                if (l == null) continue;
                if (l.gameObject.layer == 5) continue;
                int id = System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(l);
                if (!BaseLightColor.ContainsKey(id))
                {
                    BaseLightColor[id] = l.color;
                    BaseLightIntensity[id] = l.intensity;
                }
                l.color = Color.Lerp(BaseLightColor[id], tint, 0.65f);
                l.intensity = BaseLightIntensity[id] * factor;
                changed++;
            }
            RenderSettings.ambientLight = ambient;
            m_Mood = key;
            RefreshPhoneState();
            return "氛围：" + label + (changed > 0 ? "（" + changed + " 盏灯已随动）" : "");
        }

        string PhoneAiCut()
        {
            var kernel = V5HarnessKernel.Shared;
            var graph = kernel.CanvasFor(m_Shell.ActiveProjectId());
            if (graph.nodes.Count == 0) m_Shell.RunAiOneSentence();
            if (m_Shell.TimelinePanel == null) return "AI 帮我剪：未就绪";
            string r = m_Shell.TimelinePanel.OneClickAutoCut("Balanced");
            return r;
        }

        string PhoneRetake()
        {
            if (m_Shell.RetakeFlow == null) return "帮我改这一镜：未就绪";
            string nodeId = m_Shell.Canvas != null ? m_Shell.Canvas.SelectedNodeId : "";
            if (string.IsNullOrEmpty(nodeId))
            {
                var graph = V5HarnessKernel.Shared.CanvasFor(m_Shell.ActiveProjectId());
                var shots = graph.NodesOfKind(V5NodeKinds.CameraShot);
                if (shots.Count > 0) nodeId = shots[0].id;
            }
            if (string.IsNullOrEmpty(nodeId)) return "帮我改这一镜：先生成一句话画布";
            return m_Shell.RetakeFlow.OpenForNode(nodeId);
        }

        string HandlePro(string cmd)
        {
            if (cmd.StartsWith("ACT_V5_PRO_FOCAL_", StringComparison.Ordinal)
                && int.TryParse(cmd.Substring("ACT_V5_PRO_FOCAL_".Length), out int mm))
                return ApplyFocal(mm);
            if (m_Director == null) m_Director = FindAnyObjectByType<Sp01TakeDirector>();
            if (m_Rig == null) m_Rig = FindAnyObjectByType<Sp01ShotRig>();
            if (m_Director == null) return "专业模式：导演链未就绪";
            switch (cmd)
            {
                case "ACT_V5_PRO_CAM_A": return SwitchCamera("A");
                case "ACT_V5_PRO_CAM_B": return SwitchCamera("B");
                case "ACT_V5_PRO_LOCK":
                    string r = m_Director.Adjust("lock");
                    RefreshProReadout(true);
                    return r;
                case "ACT_V5_PRO_UP": return ProAdjust("up");
                case "ACT_V5_PRO_DOWN": return ProAdjust("down");
                case "ACT_V5_PRO_PITCH_UP": return ProAdjust("pitchu");
                case "ACT_V5_PRO_PITCH_DOWN": return ProAdjust("pitchd");
                case "ACT_V5_PRO_LEFT": return ProAdjust("left");
                case "ACT_V5_PRO_RIGHT": return ProAdjust("right");
                case "ACT_V5_PRO_PASSPORT":
                    var desk = FindAnyObjectByType<Sp01EditDesk>(FindObjectsInactive.Include);
                    string dr = desk != null ? desk.Toggle() : Sp01CommandMap.Route("ACT_DESK");
                    return "护照详情：" + dr;
                case "ACT_V5_PRO_CUT":
                    if (m_Shell.TimelinePanel != null) { m_Shell.TimelinePanel.Open(); return "多轨精剪：已打开"; }
                    return "多轨精剪：未就绪";
                case "ACT_V5_PRO_GRAB": return EnsureBigCamera();
            }
            return "专业模式：未知操作 " + cmd;
        }

        string SwitchCamera(string cam)
        {
            if (m_Rig == null) return "机位：未就绪";
            if (m_Rig.ActiveCamera != cam) m_Director.Adjust("swap");
            RefreshProReadout(true);
            return "机位：已切到 " + m_Rig.ActiveCamera;
        }

        string ProAdjust(string op)
        {
            string r = m_Director.Adjust(op);
            RefreshProReadout(true);
            return r;
        }

        string ApplyFocal(int mm)
        {
            if (m_Rig == null || m_Rig.filmCamera == null) return "焦段：机位未就绪";
            float target = 2f * Mathf.Atan(18f / Mathf.Max(1f, mm)) * Mathf.Rad2Deg;
            if (m_Director != null)
            {
                for (int i = 0; i < 14; i++)
                {
                    float cur = m_Rig.filmCamera.fieldOfView;
                    if (Mathf.Abs(cur - target) <= 1.5f) break;
                    m_Director.Adjust(cur < target ? "wide" : "tele", m_Rig.ActiveCamera);
                }
            }
            else m_Rig.filmCamera.fieldOfView = target;
            RefreshProReadout(true);
            float nowFov = m_Rig.filmCamera.fieldOfView;
            float nowFocal = 18f / Mathf.Tan(Mathf.Max(5f, nowFov) * 0.5f * Mathf.Deg2Rad);
            return "焦段：已设为 " + mm + "mm（当前约 " + nowFocal.ToString("0") + "mm）";
        }

        string EnsureBigCamera()
        {
            var existing = FindObjectsByType<Sp01CameraItem>(FindObjectsInactive.Exclude);
            if (existing.Length > 0 && existing[0] != null)
            {
                m_BigCam = existing[0].GetComponent<Sp01WorldItem>();
                return "大摄影机：已就绪（可抓取 / 切换握持形态）";
            }
            var item = Sp01WorldItem.Spawn("camera", "user.prop.cam_big_" + Guid.NewGuid().ToString("N").Substring(0, 6), "大摄影机");
            if (item == null) return "大摄影机：素材不可用";
            Sp01EntityRegistry.ApplyBasePose(item.Id, new Vector3(0.30f, 0.02f, -0.28f), 0f);
            Sp01ProjectDocument.SaveFromScene();
            m_BigCam = item;
            if (m_Shell != null) m_Shell.PushUndo(item.Id, () => { if (item != null) item.gameObject.SetActive(false); });
            return "大摄影机：已放入沙盘，可抓取 / 肩扛操控";
        }

        void RefreshProReadout(bool force)
        {
            if (!force && Time.unscaledTime < m_NextProRefresh) return;
            m_NextProRefresh = Time.unscaledTime + 0.25f;
            if (m_Rig == null) m_Rig = FindAnyObjectByType<Sp01ShotRig>();
            if (m_Director == null) m_Director = FindAnyObjectByType<Sp01TakeDirector>();
            if (m_Rig == null || m_Rig.filmCamera == null)
            {
                SetLabel(m_ProNumbers, "专业控制：机位未就绪");
                SetLabel(m_ProVerdict, "越轴/遮挡：待机");
                return;
            }
            var film = m_Rig.filmCamera;
            var parent = film.transform.parent;
            Vector3 lp = parent != null ? parent.InverseTransformPoint(film.transform.position) : film.transform.position;
            float pitch = Mathf.DeltaAngle(0f, film.transform.eulerAngles.x);
            float yaw = Mathf.DeltaAngle(0f, film.transform.eulerAngles.y);
            float focal = 18f / Mathf.Tan(Mathf.Max(5f, film.fieldOfView) * 0.5f * Mathf.Deg2Rad);
            string cam = m_Rig.ActiveCamera;
            SetLabel(m_ProNumbers, $"{cam} · 高度 {lp.y:0.00}m · 俯仰 {pitch:+0;-0;0}° · 平移 {yaw:0}° · 焦段 {focal:0}mm");

            string verdict = m_Director != null ? m_Director.FrameVerdict() : "出画：待判";
            string axis = m_AxisWarn ? "越轴提示" : "越轴正常";
            string occl = "无遮挡";
            var actor = Sp01EntityRegistry.FindLeadActor();
            if (actor != null)
            {
                Vector3 camPos = film.transform.position;
                Vector3 toActor = actor.position + Vector3.up * 0.06f - camPos;
                Vector3 flat = Vector3.ProjectOnPlane(toActor, Vector3.up);
                float side = Vector3.Dot(flat, Vector3.ProjectOnPlane(film.transform.right, Vector3.up));
                bool posSide = side >= 0f;
                if (m_HaveSide && posSide != m_LastSide) m_AxisWarn = true;
                m_HaveSide = true;
                m_LastSide = posSide;
                axis = m_AxisWarn ? "越轴提示" : "越轴正常";
                var hits = Physics.RaycastAll(camPos, toActor.normalized, toActor.magnitude - 0.03f, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < hits.Length; i++)
                {
                    var c = hits[i].collider;
                    if (c == null) continue;
                    if (c.gameObject.layer == 5) continue;
                    if (actor != null && c.transform.IsChildOf(actor)) continue;
                    if (c.GetComponentInParent<Sp01CameraItem>() != null) continue;
                    if (c.GetComponentInParent<V5ViewpointCamera>() != null) continue;
                    occl = "遮挡提示";
                    break;
                }
            }
            SetLabel(m_ProVerdict, V5SpatialKit.Shorten("越轴/遮挡：" + axis + " · " + occl + " · " + verdict, 22));
            int best = 0; float bestDiff = float.MaxValue;
            for (int i = 0; i < FocalMm.Length; i++)
            {
                float diff = Mathf.Abs(focal - FocalMm[i]);
                if (diff < bestDiff) { bestDiff = diff; best = i; }
            }
            for (int i = 0; i < m_FocalChips.Length; i++) SelectChip(m_FocalChips[i], i == best && bestDiff < 8f);
        }

        string ExportFilmAndPassport()
        {
            var dir = FindAnyObjectByType<Sp01TakeDirector>();
            string msg = dir != null ? dir.SaveBoth() : "无导演链";
            Sp01ProjectDocument.SaveFromScene();
            var ex = FindAnyObjectByType<Sp01ExportBridge>();
            string report = "未挂载导出桥";
            if (ex != null)
            {
                ex.ExportAllDeliverables();
                report = ex.LastReport.Count > 0 ? ex.LastReport[ex.LastReport.Count - 1] : "已执行";
            }
            RefreshTopState();
            return "导出成片与护照：" + msg + " · " + report;
        }

    }
}
