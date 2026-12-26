// V5 空间工作台入口桥：把 2.5D 弧面画布开关、手边参数建模卡、AI 一句话生成（离线普惠可用）
// 干净挂到 SP01_Studio 既有工作流上，不改旧首页 / 双机位拍摄 / 回看主链。
// 交互全部沿用 Sp01Piece → Sp01SpatialChannel → Sp01CommandMap 既有链路（ACT_V5_* 前缀）。
// PICO SpatialAdapter 6.3：所有 UI 构建在 Start/Update 显式初始化中完成，Awake 不创建任何物体。

using System;
using System.Collections.Generic;
using System.IO;
using ShotField.RuntimeUI;
using ShotField.SP01.Harness;
using TMPro;
using UnityEngine;

namespace ShotField.SP01.V5
{
    public sealed class V5StudioShellBridge : MonoBehaviour
    {
        public static V5StudioShellBridge Instance { get; private set; }

        public V5SpatialCanvasArc Canvas { get; private set; }
        public V5ObjectInspectorCard Inspector { get; private set; }
        public V5TimelineAutoCutPanel TimelinePanel { get; private set; }
        public V5TargetedRetakeFlow RetakeFlow { get; private set; }
        public V5WristMenuAndViewpoint Wrist { get; private set; }
        public V5ProductExperience Experience { get; private set; }
        public V5SettingsCenter SettingsCenter { get; private set; }
        public bool IsSettingsOpen => SettingsCenter != null && SettingsCenter.IsOpen;
        public V5VoiceDirector Voice { get; private set; }
        public V5ActorMotionEditorPanel Motion { get; private set; }
        public V5LabEntrances LabEntrances { get; private set; }
        public V5SnapLevel SnapMode { get; private set; } = V5SnapLevel.Ground;
        public string LastNote { get; private set; } = "V5：待运行";
        public bool CanvasOpen { get; private set; }
        public Sp01Piece SelectedPiece => m_LastBound;
        /// <summary>一键清场状态（单一状态源）：只记录清场/恢复，不移动任何窗口；恢复后由各面板按原参数复位。</summary>
        public bool ChromeCleared { get; private set; }

        Transform m_EntryRoot;
        TextMeshPro m_CanvasLabel;
        bool m_Built;
        public static bool OwnsOnSiteHud => Instance && Instance.isActiveAndEnabled &&
            Instance.m_Built && Instance.Experience && !Sp01Projects.Home && !Sp01GuideCard.LessonVisible;
        string m_LastProject = "";
        Sp01Piece m_LastBound;
        V5ParametricEntity m_StageEntity;
        readonly Dictionary<string, GameObject> m_SubjectBindings = new Dictionary<string, GameObject>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<Sp01Piece, V5ParametricEntity> m_Converted = new Dictionary<Sp01Piece, V5ParametricEntity>();
        Sp01SpatialChannel m_Channel;
        Sp01PointerInput m_Pointer;
        Sp01OnSite m_Site;
        Sp01EditDesk m_Desk;
        Sp01NetworkPanel m_Net;
        Sp01LabPanel m_Lab;
        Sp01AssetPanel m_Assets;
        Sp01ToolRail m_Rail;
        Sp01ObjectContext m_ObjectContext;
        bool m_HidRailByV5;
        int m_LastBlankTapSerial;
        int m_OverlayNotifyDepth;

        /// <summary>是否有任一聚焦浮层占屏（画布/粗剪/调这镜/模型配置/设置展开），供工作区收起 chrome。</summary>
        public bool IsFocusOverlayOpen =>
            (Canvas != null && Canvas.IsOpen)
            || (TimelinePanel != null && TimelinePanel.IsOpen)
            || (RetakeFlow != null && RetakeFlow.IsOpen)
            || (Voice != null && Voice.IsOpen)
            || (LabEntrances != null && LabEntrances.IsOpen)
            || (Motion != null && Motion.IsOpen)
            || (Experience != null && Experience.IsModalOpen);

        /// <summary>聚焦浮层互斥：打开任一浮层时自动收起其它浮层并退掉属性卡，避免多层面板撞车。</summary>
        public void NotifyOverlayOpened(string which)
        {
            if (!m_Built || m_OverlayNotifyDepth > 0) return;
            m_OverlayNotifyDepth++;
            try
            {
                if (ChromeCleared) ChromeCleared = false;
                if (which != "canvas" && Canvas != null && Canvas.IsOpen)
                {
                    CanvasOpen = false;
                    Canvas.SetOpen(false);
                }
                if (which != "timeline" && TimelinePanel != null && TimelinePanel.IsOpen) TimelinePanel.Close();
                if (which != "retake" && RetakeFlow != null && RetakeFlow.IsOpen) RetakeFlow.Close();
                if (which != "model" && Experience != null) Experience.CloseModelPanel();
                if (which != "settings" && Experience != null) Experience.CollapseTop();
                if (which != "voice" && Voice != null && Voice.IsOpen) Voice.Close();
                if (which != "motion" && Motion && Motion.IsOpen) Motion.Close();
                if (which != "lab" && LabEntrances != null && LabEntrances.IsOpen) LabEntrances.Close();
                if (Inspector != null && Inspector.Visible) Inspector.Hide();
            }
            finally { m_OverlayNotifyDepth--; }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Spawn()
        {
            if (Instance != null) return;
            var found = FindAnyObjectByType<V5StudioShellBridge>();
            if (found != null) { Instance = found; return; }
            var go = new GameObject("[V5StudioShellBridge]");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<V5StudioShellBridge>();
        }

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
        }

        void Start() { EnsureBuilt(); }

        void EnsureBuilt()
        {
            if (m_Built) return;
            m_Built = true;
            Canvas = gameObject.AddComponent<V5SpatialCanvasArc>();
            Canvas.Build(this);
            Inspector = gameObject.AddComponent<V5ObjectInspectorCard>();
            Inspector.Build(this);
            TimelinePanel = gameObject.AddComponent<V5TimelineAutoCutPanel>();
            TimelinePanel.Build(this);
            RetakeFlow = gameObject.AddComponent<V5TargetedRetakeFlow>();
            RetakeFlow.Build(this);
            Wrist = gameObject.AddComponent<V5WristMenuAndViewpoint>();
            Wrist.Build(this);
            Experience = gameObject.AddComponent<V5ProductExperience>();
            Experience.Build(this);
            SettingsCenter = gameObject.AddComponent<V5SettingsCenter>();
            SettingsCenter.Build(this);
            SnapMode = V5GameSettings.SnapLevel;
            Voice = gameObject.AddComponent<V5VoiceDirector>();
            Voice.Build(this);
            LabEntrances = gameObject.AddComponent<V5LabEntrances>();
            LabEntrances.Build(this);
            Motion = gameObject.AddComponent<V5ActorMotionEditorPanel>();
            Motion.Build(this);
            V5HarnessKernel.Shared.OnlineAdapterProvider = () => V5ModelSlots.BuildAdapter();
            // Step 4 三层频率 HUD 合并去重：空间画布/撤销/AI 已并入高频条与左腕表，不再创建旧四键入口条。
        }

        void BuildEntryBar()
        {
            var rootGo = new GameObject("[V5EntryBar]");
            rootGo.transform.SetParent(transform, false);
            m_EntryRoot = rootGo.transform;
            const float btnW = 0.158f, btnH = 0.054f, gap = 0.012f;
            float plateW = btnW * 2f + gap + 0.024f;
            float plateH = btnH * 2f + gap + 0.024f;
            Sp01RailGfx.Plate("Plate", m_EntryRoot, new Vector2(plateW, plateH), V5SpatialKit.CardDark, 0.004f, SpatialUiKit.CornerCard);
            float x = (btnW + gap) * 0.5f, y = (btnH + gap) * 0.5f;
            var b0 = V5SpatialKit.AddChip(m_EntryRoot, "Btn_Canvas", new Vector3(-x, y, 0f), new Vector2(btnW, btnH), "空间画布", "ACT_V5_CANVAS");
            V5SpatialKit.AddChip(m_EntryRoot, "Btn_Ai", new Vector3(x, y, 0f), new Vector2(btnW, btnH), "AI 设想片场", "ACT_V5_AI", true);
            V5SpatialKit.AddChip(m_EntryRoot, "Btn_Model", new Vector3(-x, -y, 0f), new Vector2(btnW, btnH), "手边建模", "ACT_V5_MODEL");
            V5SpatialKit.AddChip(m_EntryRoot, "Btn_Undo", new Vector3(x, -y, 0f), new Vector2(btnW, btnH), "撤销", "ACT_V5_UNDO");
            m_CanvasLabel = V5SpatialKit.LabelOf(b0);
            V5SpatialKit.SetLayer(m_EntryRoot.gameObject, 5);
            V5SpatialKit.EnsureDeviceRegistered(m_EntryRoot.gameObject);
        }

        void Update()
        {
            if (!m_Built) EnsureBuilt();
            if (Canvas == null) return;
            RefreshOwners();
            string proj = ActiveProjectId();
            if (proj != m_LastProject)
            {
                m_LastProject = proj;
                // The shell survives scene reloads. Never carry a modal, overlay or cleared HUD into a different project.
                m_OverlayNotifyDepth = 0;
                ChromeCleared = false;
                NotifyOverlayOpened("project");
                if (Canvas != null && Canvas.IsOpen) Canvas.SetOpen(false);
                if (TimelinePanel != null && TimelinePanel.IsOpen) TimelinePanel.Close();
                if (RetakeFlow != null && RetakeFlow.IsOpen) RetakeFlow.Close();
                if (Voice != null && Voice.IsOpen) Voice.Close();
                if (LabEntrances != null && LabEntrances.IsOpen) LabEntrances.Close();
                if (Motion != null && Motion.IsOpen) Motion.Close();
                if (Inspector != null) Inspector.Hide();
                Motion.ResetProject();
                CanvasOpen = false;
                if (TimelinePanel != null) TimelinePanel.OnProjectChanged();
                if (RetakeFlow != null) RetakeFlow.OnProjectChanged();
                if (Wrist != null) Wrist.OnProjectChanged();
                V5ActorLivingIdle.AttachAllInStage();
                if (SettingsCenter != null) SettingsCenter.Close();
                if (Experience != null) { Experience.CloseModelPanel(); Experience.CollapseTop(); }
                m_LastBound = null;
                m_StageEntity = null;
                m_SubjectBindings.Clear();
                m_Converted.Clear();
            }
            bool hide = IsUiHidden();
            // 画布展开时暂收旧工具条与对象上下文卡，把上方视野还给弧面画布；收起画布即恢复，不改旧业务。
            if (!hide && CanvasOpen)
            {
                if (m_Rail != null && m_Rail.Visible)
                {
                    m_Rail.SetVisible(false);
                    m_HidRailByV5 = true;
                }
            }
            else if (m_HidRailByV5 && !hide)
            {
                if (m_Rail != null) m_Rail.SetVisible(true);
                m_HidRailByV5 = false;
            }
            bool modalV5 = Motion.IsOpen || (TimelinePanel != null && TimelinePanel.IsOpen)
                           || (RetakeFlow != null && RetakeFlow.IsOpen)
                           || (Canvas != null && Canvas.IsOpen)
                           || (Voice != null && Voice.IsOpen)
                           || (LabEntrances != null && LabEntrances.IsOpen);
            bool polishModal = Experience != null && Experience.IsModalOpen;
            bool focusAny = modalV5 || polishModal;
            // Step 4 起高频/中频/低频由 V5ProductExperience 与腕表/属性卡统一承担，旧入口条退场减负。
            bool showEntry = false;
            if (m_EntryRoot != null)
            {
                if (m_EntryRoot.gameObject.activeSelf != showEntry) m_EntryRoot.gameObject.SetActive(showEntry);
                if (showEntry) FollowEntryBar();
            }
            if (m_CanvasLabel != null)
            {
                string want = CanvasOpen ? "收起画布" : "空间画布";
                if (m_CanvasLabel.text != want) m_CanvasLabel.text = want;
            }
            Canvas.SetVisible(!hide && !polishModal);
            if (TimelinePanel != null) TimelinePanel.SetVisible(!hide && !polishModal);
            if (RetakeFlow != null) RetakeFlow.SetVisible(!hide && !polishModal);
            bool wristShow = !hide && !ChromeCleared && !(Inspector != null && Inspector.Visible) && !focusAny;
            if (Wrist != null) Wrist.SetVisible(wristShow);
            if (Voice != null) Voice.SetVisible(!hide && !polishModal);
            if (LabEntrances != null) LabEntrances.SetVisible(!hide && !polishModal);
            bool inside = m_Site && m_Site.Inside;
            Motion.SetVisible(!ChromeCleared && !polishModal && !Sp01GuideCard.LessonVisible &&
                !Sp01Projects.Home && !Sp01ToolRail.Recording && !Sp01Session.Replaying &&
                !Sp01ExportBridge.FilmBusy && !Sp01CaptureIsolation.Suppressed && !Sp01AudienceLab.ActiveReviewing &&
                (!hide || inside), inside);
            if (hide)
            {
                if (Inspector != null && Inspector.Visible) Inspector.Hide();
                m_LastBound = null;
                SyncObjectContext(false);
                return;
            }
            // The canvas supports direct entity editing. Timeline, retake and stage controls own their input.
            bool exclusive = polishModal || Motion.IsOpen || TimelinePanel.IsOpen || RetakeFlow.IsOpen ||
                Voice.IsOpen || LabEntrances.IsOpen || ChromeCleared;
            if (exclusive)
            {
                if (Inspector.Visible) Inspector.Hide();
            }
            else UpdateSelection();
            UpdateHover();
            SyncObjectContext((Inspector != null && Inspector.Visible) || CanvasOpen || modalV5);
        }

        public void RefreshAfterMutation()
        {
            if (Canvas != null && Canvas.IsOpen) Canvas.RefreshGraph();
            if (Inspector != null && Inspector.Visible) Inspector.Refresh();
            if (TimelinePanel != null && TimelinePanel.IsOpen) TimelinePanel.Open();
        }

        void SyncObjectContext(bool suppress)
        {
            if (m_ObjectContext == null) return;
            if (suppress)
            {
                if (m_ObjectContext.enabled)
                {
                    m_ObjectContext.Close();
                    m_ObjectContext.enabled = false;
                }
            }
            else if (!m_ObjectContext.enabled)
            {
                m_ObjectContext.enabled = true;
            }
        }

        void RefreshOwners()
        {
            if (m_Channel == null) m_Channel = FindAnyObjectByType<Sp01SpatialChannel>();
            if (m_Pointer == null) m_Pointer = FindAnyObjectByType<Sp01PointerInput>();
            if (m_Site == null) m_Site = FindAnyObjectByType<Sp01OnSite>();
            if (m_Desk == null) m_Desk = FindAnyObjectByType<Sp01EditDesk>(FindObjectsInactive.Include);
            if (m_Net == null) m_Net = FindAnyObjectByType<Sp01NetworkPanel>(FindObjectsInactive.Include);
            if (m_Lab == null) m_Lab = FindAnyObjectByType<Sp01LabPanel>(FindObjectsInactive.Include);
            if (m_Assets == null) m_Assets = FindAnyObjectByType<Sp01AssetPanel>(FindObjectsInactive.Include);
            if (m_Rail == null) m_Rail = FindAnyObjectByType<Sp01ToolRail>(FindObjectsInactive.Include);
            if (m_ObjectContext == null) m_ObjectContext = FindAnyObjectByType<Sp01ObjectContext>(FindObjectsInactive.Include);
        }

        bool IsUiHidden()
        {
            if (Sp01Root.Instance == null || Camera.main == null) return true;
            if (Sp01Projects.Home) return true;
            if (Sp01ToolRail.Recording || Sp01Session.Replaying || Sp01ExportBridge.FilmBusy) return true;
            if (Sp01CaptureIsolation.Suppressed || Sp01AudienceLab.ActiveReviewing) return true;
            if (m_Site != null && m_Site.Inside) return true;
            if (m_Desk != null && m_Desk.IsOpen) return true;
            if (m_Net != null && m_Net.IsOpen) return true;
            if (m_Lab != null && m_Lab.IsOpen) return true;
            if (m_Assets != null && m_Assets.Requested) return true;
            return false;
        }

        void FollowEntryBar()
        {
            var cam = Camera.main;
            if (cam == null || m_EntryRoot == null) return;
            // 编辑器按真实相机位姿摆到左下空白区；设备端仍走窗口代理头夹紧，避免落出 SpatialCamera 体积。
            Transform basis = Application.isMobilePlatform ? (V5SpatialKit.Head(cam) ?? cam.transform) : cam.transform;
            Vector3 pos = basis.position + basis.forward * 0.82f - basis.right * 0.35f - basis.up * 0.12f;
            if (Application.isMobilePlatform) pos = Sp01UiAnchor.Clamp(pos, 0.10f);
            m_EntryRoot.position = Vector3.Lerp(m_EntryRoot.position, pos, 0.4f);
            Vector3 dir = pos - basis.position;
            if (dir.sqrMagnitude > 1e-4f)
                m_EntryRoot.rotation = Quaternion.Slerp(m_EntryRoot.rotation,
                    Quaternion.LookRotation(dir.normalized, basis.up), 0.4f);
        }

        void UpdateSelection()
        {
            if (Inspector == null) return;
            if (m_Pointer != null && m_Pointer.BlankTapSerial != m_LastBlankTapSerial)
            {
                m_LastBlankTapSerial = m_Pointer.BlankTapSerial;
                if (Inspector.Visible) Inspector.Hide();
                m_LastBound = null;
            }
            Sp01Piece cur = m_Pointer != null ? m_Pointer.Current : null;
            if (cur != null && (IsUiPiece(cur.pieceId) || cur.GetComponent<Sp01CamBody>() != null)) cur = null;
            if (cur != null)
            {
                var vp = cur.GetComponent<V5ViewpointCamera>();
                if (vp != null)
                {
                    m_LastBound = cur;
                    if (Wrist != null) Wrist.FocusViewpoint(vp);
                    if (Inspector != null && Inspector.Visible) Inspector.Hide();
                    return;
                }
                var ent = ResolveParametricFor(cur);
                if (cur != m_LastBound || ent != Inspector.Target)
                {
                    m_LastBound = cur;
                    Inspector.Bind(cur, ent);
                }
            }
            else if (m_LastBound != null && (m_LastBound == null || !m_LastBound.gameObject.activeInHierarchy
                     || m_LastBound.gameObject.scene != UnityEngine.SceneManagement.SceneManager.GetActiveScene()))
            {
                m_LastBound = null;
                Inspector.Hide();
            }
        }

        void UpdateHover()
        {
            if (Canvas == null || !Canvas.IsOpen) return;
            string hover = m_Pointer != null ? m_Pointer.HoveredId : null;
            const string prefix = "ACT_V5_NODE_";
            if (!string.IsNullOrEmpty(hover) && hover.StartsWith(prefix, StringComparison.Ordinal))
                Canvas.SetHoverNode(hover.Substring(prefix.Length));
            else Canvas.SetHoverNode("");
        }

        static bool IsUiPiece(string id)
        {
            if (string.IsNullOrEmpty(id)) return true;
            return id.StartsWith("ACT_", StringComparison.Ordinal) || id.StartsWith("TRK_", StringComparison.Ordinal)
                   || id.StartsWith("WIN_", StringComparison.Ordinal) || id.StartsWith("V5_", StringComparison.Ordinal);
        }

        V5ParametricEntity ResolveParametricFor(Sp01Piece piece)
        {
            if (piece == null) return null;
            var ent = piece.GetComponent<V5ParametricEntity>();
            if (ent != null) return ent;
            if (m_Converted.TryGetValue(piece, out ent) && ent != null) return ent;
            return null;
        }

        public string ActiveProjectId() => !string.IsNullOrEmpty(Sp01Projects.CurrentId) ? Sp01Projects.CurrentId : "legacy";

        public static string Route(string commandId)
        {
            var inst = Instance;
            if (inst == null)
            {
                inst = FindAnyObjectByType<V5StudioShellBridge>();
                if (inst == null)
                {
                    var go = new GameObject("[V5StudioShellBridge]");
                    inst = go.AddComponent<V5StudioShellBridge>();
                }
                Instance = inst;
            }
            return inst.HandleCommand(commandId);
        }

        public string HandleCommand(string commandId)
        {
            if (!m_Built) EnsureBuilt();
            if (!string.IsNullOrEmpty(commandId) && (commandId == "ACT_V5_SET" || commandId.StartsWith("ACT_V5_SET_", StringComparison.Ordinal)))
                return Feedback(SettingsCenter != null ? SettingsCenter.HandleCommand(commandId) : "设置中心：未就绪");
            if (!string.IsNullOrEmpty(commandId) && (commandId == "ACT_V5_MC" || commandId.StartsWith("ACT_V5_MC_", StringComparison.Ordinal)))
            {
                if (SettingsCenter != null && SettingsCenter.IsOpen) return Feedback(SettingsCenter.HandleCommand(commandId));
                return Feedback(Experience != null ? Experience.HandleCommand(commandId) : "模型配置：未就绪");
            }
            if (!string.IsNullOrEmpty(commandId) && commandId.StartsWith("ACT_V5_NODE_", StringComparison.Ordinal))
                return Feedback(HandleNodeClick(commandId.Substring("ACT_V5_NODE_".Length)));
            if (commandId != null && (commandId.StartsWith("ACT_V5_ACT_", StringComparison.Ordinal) ||
                commandId.StartsWith("ACT_V5_PROP_", StringComparison.Ordinal) ||
                commandId.StartsWith("ACT_V5_ASPECT_", StringComparison.Ordinal) ||
                commandId.StartsWith("ACT_V5_SWAP_", StringComparison.Ordinal)))
                return Feedback(Motion.HandleCommand(commandId));
            switch (commandId)
            {
                case "ACT_V5_CANVAS":
                    ToggleCanvas();
                    return Feedback(LastNote);
                case "ACT_V5_AI":
                    RunAiOneSentence();
                    return Feedback(LastNote);
                case "ACT_V5_MODEL":
                    ToggleInspectorDemo();
                    return Feedback(LastNote);
                case "ACT_V5_UNDO":
                    return Feedback(UndoLastStep());
                case "ACT_V5_TL":
                    return Feedback(TimelinePanel != null ? TimelinePanel.Toggle() : "粗剪：未就绪");
                case "ACT_V5_RETAKE":
                    return Feedback(OpenRetakeForSelected());
                case "ACT_V5_CLEAR":
                    ChromeCleared = !ChromeCleared;
                    return Feedback(ChromeCleared ? "已清场：界面已收起，点「恢复工作台」回来" : "已恢复工作台：窗口回到清场前位置");
            }
            if (!string.IsNullOrEmpty(commandId) && commandId.StartsWith("ACT_V5_VOICE", StringComparison.Ordinal))
                return Feedback(Voice != null ? Voice.HandleCommand(commandId) : "语音导演：未就绪");
            if (!string.IsNullOrEmpty(commandId) && (commandId == "ACT_V5_LAB" || commandId.StartsWith("ACT_V5_LAB_", StringComparison.Ordinal)))
                return Feedback(LabEntrances != null ? LabEntrances.HandleCommand(commandId) : "实验室能力：未就绪");
            if (!string.IsNullOrEmpty(commandId)
                && (commandId == "ACT_V5_TOP" || commandId.StartsWith("ACT_V5_TOP_", StringComparison.Ordinal)
                    || commandId.StartsWith("ACT_V5_LF_", StringComparison.Ordinal)
                    || commandId.StartsWith("ACT_V5_HF_", StringComparison.Ordinal)
                    || commandId.StartsWith("ACT_V5_PH_", StringComparison.Ordinal)
                    || commandId.StartsWith("ACT_V5_PRO_", StringComparison.Ordinal)
                    || commandId.StartsWith("ACT_V5_CW_", StringComparison.Ordinal)
                    || commandId == "ACT_V5_MC" || commandId.StartsWith("ACT_V5_MC_", StringComparison.Ordinal)))
                return Feedback(Experience != null ? Experience.HandleCommand(commandId) : "V5：产品体验层未就绪");
            if (!string.IsNullOrEmpty(commandId) && commandId.StartsWith("ACT_V5_TL_", StringComparison.Ordinal))
                return Feedback(TimelinePanel != null ? TimelinePanel.HandleCommand(commandId) : "粗剪：未就绪");
            if (!string.IsNullOrEmpty(commandId) && commandId.StartsWith("ACT_V5_RT_", StringComparison.Ordinal))
                return Feedback(RetakeFlow != null ? RetakeFlow.HandleCommand(commandId) : "AI 帮我调这镜：未就绪");
            if (!string.IsNullOrEmpty(commandId) && commandId.StartsWith("ACT_V5_W_", StringComparison.Ordinal))
                return Feedback(Wrist != null ? Wrist.HandleCommand(commandId) : "腕表：未就绪");
            if (!string.IsNullOrEmpty(commandId) && commandId.StartsWith("ACT_V5_VP_", StringComparison.Ordinal))
                return Feedback(Wrist != null ? Wrist.HandleCommand(commandId) : "视点相机：未就绪");
            if (commandId == "ACT_V5_DELETE")
                return Feedback(Wrist != null ? Wrist.DeleteSelected() : "删除：未就绪");
            if (!string.IsNullOrEmpty(commandId) && commandId.StartsWith("ACT_V5_", StringComparison.Ordinal))
            {
                if (Inspector != null)
                {
                    string r = Inspector.HandleCommand(commandId);
                    return Feedback(r);
                }
                return Feedback("V5：属性卡未就绪");
            }
            return Feedback("V5：未知操作");
        }

        string Feedback(string msg)
        {
            LastNote = msg ?? "";
            if (m_Channel == null) m_Channel = FindAnyObjectByType<Sp01SpatialChannel>();
            if (m_Channel != null) m_Channel.FeedbackText = LastNote;
            Debug.Log("[V5SHELL] " + LastNote);
            return LastNote;
        }

        string OpenRetakeForSelected()
        {
            if (RetakeFlow == null) return "AI 帮我调这镜：未就绪";
            string nodeId = Canvas != null ? Canvas.SelectedNodeId : "";
            if (string.IsNullOrEmpty(nodeId) && TimelinePanel != null && TimelinePanel.SelectedClip != null)
                nodeId = TimelinePanel.SelectedClip.sourceShotId;
            if (string.IsNullOrEmpty(nodeId)) return "AI 帮我调这镜：先选一个镜头或节点";
            return RetakeFlow.OpenForNode(nodeId);
        }

        public void ToggleCanvas()
        {
            if (!m_Built) EnsureBuilt();
            bool open = !Canvas.IsOpen;
            CanvasOpen = open;
            if (open)
            {
                EnsureCanvasSeeded();
                CanvasOpen = true;
                Canvas.SetOpen(true);
                LastNote = "V5：2.5D 环绕弧面画布已展开";
            }
            else
            {
                Canvas.SetOpen(false);
                LastNote = "V5：空间画布已收起";
            }
        }

        public void SetCanvasOpen(bool open)
        {
            if (open == Canvas.IsOpen) return;
            ToggleCanvas();
        }

        void ToggleInspectorDemo()
        {
            if (Inspector == null) { LastNote = "V5：属性卡未就绪"; return; }
            if (Inspector.Visible) { Inspector.Hide(); m_LastBound = null; LastNote = "V5：手边建模卡已关闭"; return; }
            if (m_LastBound != null)
            {
                Inspector.Bind(m_LastBound, ResolveParametricFor(m_LastBound));
                LastNote = "V5：手边建模卡已打开";
                return;
            }
            // 没有选中物体：在沙盘空位生成一个参数体并直接绑定属性卡，便于新用户立刻上手。
            var stage = Sp01Root.Instance != null ? Sp01Root.Instance.Stage : null;
            if (stage == null) { LastNote = "V5：片场尚未就绪"; return; }
            var spec = SandboxSpecFrom(null);
            var entity = V5ParametricEntity.Create(stage, "参数化练习体", "user.prop.v5_" + Guid.NewGuid().ToString("N").Substring(0, 8),
                spec, PrimaryPaletteColor(ActiveProjectId()), FindFreeTableSpot(), 0f);
            m_StageEntity = entity;
            PushUndo(entity.EntityId, () => { if (entity != null) entity.gameObject.SetActive(false); });
            m_LastBound = entity.Piece;
            Inspector.BindEntity(entity);
            LastNote = "V5：已生成参数体并打开手边建模卡";
        }

        string PromptForProject()
        {
            var meta = Sp01Projects.ReadMeta(ActiveProjectId());
            if (meta != null)
            {
                string title = (meta.title ?? "").Trim();
                string story = (meta.story ?? "").Replace("\n", " ").Replace("\r", " ").Trim();
                string combined = string.IsNullOrEmpty(title) ? story : title + "，" + story;
                if (!string.IsNullOrWhiteSpace(combined))
                    return combined.Length > 80 ? combined.Substring(0, 80) : combined;
            }
            return "雨夜便利店门口，主角撑伞走来，镜头缓慢推近，10秒";
        }

        bool EnsureCanvasSeeded()
        {
            var kernel = V5HarnessKernel.Shared;
            string proj = ActiveProjectId();
            var graph = kernel.CanvasFor(proj);
            if (graph.nodes.Count > 0) return false;
            var prev = kernel.OnlineAdapterProvider;
            kernel.OnlineAdapterProvider = null; // 自动铺底固定离线规则，零配置不触发网络
            try { kernel.RunOneSentenceAsync(PromptForProject(), proj, "v5seed_" + Guid.NewGuid().ToString("N").Substring(0, 8)).GetAwaiter().GetResult(); }
            finally { kernel.OnlineAdapterProvider = prev; }
            return kernel.CanvasFor(proj).nodes.Count > 0;
        }

        System.Threading.CancellationTokenSource m_AiCts;
        public bool IsAiBusy { get; private set; }

        public void CancelAiOneSentence()
        {
            if (m_AiCts == null) return;
            try { m_AiCts.Cancel(); } catch { }
            m_AiCts.Dispose();
            m_AiCts = null;
            IsAiBusy = false;
            LastNote = "AI 设想片场：已取消";
        }

        public void RunAiOneSentence()
        {
            if (!m_Built) EnsureBuilt();
            string prompt = PromptForProject();
            var kernel = V5HarnessKernel.Shared;
            string proj = ActiveProjectId();
            bool hasOnline = !LabFeatureFlags.OfflineDemo && kernel.OnlineAdapterProvider != null;
            IHarnessModelAdapter onlineAdapter = null;
            if (hasOnline)
            {
                try { onlineAdapter = kernel.OnlineAdapterProvider(); } catch { onlineAdapter = null; }
            }
            if (onlineAdapter != null && Application.isPlaying)
            {
                // 0.2.3/0.3.0：在线模型走真异步协程轮询，绝不在主线程 .GetAwaiter().GetResult() 卡死渲染。
                CancelAiOneSentence();
                m_AiCts = new System.Threading.CancellationTokenSource();
                IsAiBusy = true;
                LastNote = "AI 设想片场：在线规划中（可随时继续操作或取消）…";
                StartCoroutine(RunAiOnlineCoroutine(prompt, proj, onlineAdapter, m_AiCts));
                return;
            }
            var prev = kernel.OnlineAdapterProvider;
            kernel.OnlineAdapterProvider = null;
            V5KernelOutcome outcome = null;
            try
            {
                var task = kernel.RunOneSentenceAsync(prompt, proj, "v5ai_" + Guid.NewGuid().ToString("N").Substring(0, 8));
                outcome = task.IsCompleted ? task.Result : null;
            }
            finally { kernel.OnlineAdapterProvider = prev; }
            ApplyAiOutcome(prompt, proj, outcome);
        }

        System.Collections.IEnumerator RunAiOnlineCoroutine(string prompt, string proj, IHarnessModelAdapter adapter,
            System.Threading.CancellationTokenSource cts)
        {
            var kernel = V5HarnessKernel.Shared;
            var task = kernel.RunOneSentenceAsync(prompt, proj,
                "v5ai_" + Guid.NewGuid().ToString("N").Substring(0, 8), null, cts.Token, adapter);
            while (!task.IsCompleted)
            {
                if (cts.IsCancellationRequested) { IsAiBusy = false; yield break; }
                yield return null;
            }
            IsAiBusy = false;
            if (m_AiCts == cts) { m_AiCts.Dispose(); m_AiCts = null; }
            ApplyAiOutcome(prompt, proj, task.IsFaulted ? null : task.Result);
        }

        void ApplyAiOutcome(string prompt, string proj, V5KernelOutcome outcome)
        {
            var kernel = V5HarnessKernel.Shared;
            if (outcome == null || !outcome.ok)
            {
                LastNote = "AI 设想片场：失败 " + (outcome != null ? outcome.stoppedReason : "null");
                return;
            }
            int spawned = MaterializeCanvas(prompt);
            CanvasOpen = true;
            Canvas.SetOpen(true);
            if (Inspector != null) Inspector.RefreshPalette();
            string fb = outcome.fallbackToOffline ? "（" + outcome.fallbackReason + "）" : "";
            LastNote = $"AI 设想片场：{outcome.adapterId}{fb} · 画布 {kernel.CanvasFor(proj).nodes.Count} 节点 · 沙盘新增 {spawned}";
        }

        int MaterializeCanvas(string prompt)
        {
            var kernel = V5HarnessKernel.Shared;
            string proj = ActiveProjectId();
            var graph = kernel.CanvasFor(proj);
            int spawned = 0;
            var subjects = graph.NodesOfKind(V5NodeKinds.Subject);
            for (int i = 0; i < subjects.Count; i++)
            {
                var node = subjects[i];
                if (string.IsNullOrEmpty(node.subjectId)) continue;
                var entry = kernel.Vault.Find(proj, node.subjectId);
                if (entry == null) continue;
                if (entry.kind == V5SubjectKinds.Palette || entry.kind == V5SubjectKinds.Scene) continue;
                if (EnsureSubjectBound(node, entry, true)) spawned++;
            }
            var stages = graph.NodesOfKind(V5NodeKinds.Stage);
            if (stages.Count > 0 && (m_StageEntity == null || !m_StageEntity.gameObject.activeInHierarchy))
            {
                var stage = Sp01Root.Instance != null ? Sp01Root.Instance.Stage : null;
                if (stage != null)
                {
                    var analysis = V5IdeaAnalysis.Analyze(prompt);
                    var spec = SandboxSpecFrom(analysis.meshSpec);
                    m_StageEntity = V5ParametricEntity.Create(stage, "参数化舞台", "user.prop.v5_stage_" + Guid.NewGuid().ToString("N").Substring(0, 6),
                        spec, PrimaryPaletteColor(proj), FindStageSpot(), 0f);
                    stages[0].resultRef = m_StageEntity.MeshId;
                    graph.SaveToFile(Path.Combine(V5SubjectVault.ProjectDirectory(proj), "canvas_graph.json"));
                    PushUndo(m_StageEntity.EntityId, () => { if (m_StageEntity != null) m_StageEntity.gameObject.SetActive(false); });
                    spawned++;
                }
            }
            return spawned;
        }

        bool EnsureSubjectBound(V5CanvasNode node, V5SubjectEntry entry, bool reuseExisting)
        {
            if (reuseExisting)
            {
                var existing = FindWorldItemBySource(entry);
                if (existing != null)
                {
                    BindSubject(node.subjectId, existing.gameObject);
                    return false;
                }
            }
            var item = SpawnSubjectViaKernel(entry, node.subjectId);
            if (item == null) return false;
            BindSubject(node.subjectId, item.gameObject);
            return true;
        }

        void BindSubject(string subjectId, GameObject go)
        {
            if (string.IsNullOrEmpty(subjectId) || go == null) return;
            m_SubjectBindings[subjectId] = go;
            var kernel = V5HarnessKernel.Shared;
            kernel.Vault.AddReference(ActiveProjectId(), subjectId, "sandboxEntity",
                go.GetComponent<Sp01Piece>() != null ? go.GetComponent<Sp01Piece>().pieceId : go.name, go.name);
            kernel.Vault.SaveProject(ActiveProjectId());
        }

        Sp01WorldItem FindWorldItemBySource(V5SubjectEntry entry)
        {
            if (entry == null) return null;
            var items = FindObjectsByType<Sp01WorldItem>(FindObjectsInactive.Exclude);
            for (int i = 0; i < items.Length; i++)
            {
                var it = items[i];
                if (it == null) continue;
                if (!string.IsNullOrEmpty(entry.sourceKey) && it.Source == entry.sourceKey) return it;
                if (!string.IsNullOrEmpty(entry.catalogId))
                {
                    var cat = Sp01AssetCatalog.Find(entry.catalogId);
                    if (cat != null && it.Source == (cat.sourceKind == "prefab" ? cat.id : cat.sourceKey)) return it;
                }
            }
            return null;
        }

        Sp01WorldItem SpawnSubjectViaKernel(V5SubjectEntry entry, string subjectId)
        {
            if (entry == null || entry.kind == V5SubjectKinds.Palette) return null;
            string catalogId = !string.IsNullOrEmpty(entry.catalogId) ? entry.catalogId : entry.sourceKey;
            var asset = Sp01AssetCatalog.Find(catalogId);
            if (asset == null) asset = Sp01AssetCatalog.FindBySource(entry.sourceKey);
            if (asset == null) return null;
            var exec = Sp01HarnessExecutor.Shared;
            string proj = exec.ActiveProjectId();
            string ver = exec.CurrentVersion();
            string title = string.IsNullOrEmpty(entry.displayName) ? "V5主体" : entry.displayName;
            if (!HarnessValidator.IsValidTitle(title)) title = "V5主体";
            Vector3 spot = FindFreeTableSpot();
            var intent = new HarnessIntent
            {
                tool = HarnessToolNames.ObjectSpawn,
                assetId = asset.id,
                title = title,
                position = new Point3Dto { x = spot.x, y = spot.y, z = spot.z },
                yawDeg = 0f
            };
            exec.State.IssueApproval(proj, ver, intent, 1);
            var receipt = V5HarnessKernel.Shared.Execute(new HarnessRequest
            {
                protocol = "sf.draft.1",
                projectId = proj,
                taskId = "v5pull",
                requestId = "v5pull_" + Guid.NewGuid().ToString("N").Substring(0, 10),
                baseVersion = ver,
                intent = intent
            });
            if (!receipt.ok)
            {
                Debug.LogWarning("[V5SHELL] pull spawn denied code=" + (receipt.error != null ? receipt.error.code : "?") +
                                 " msg=" + (receipt.error != null ? receipt.error.message : ""));
                return null;
            }
            var summary = receipt.resultData as EntitySummaryDto;
            if (summary == null) return null;
            var entity = Sp01EntityRegistry.Resolve(summary.entityId);
            var item = entity != null && entity.Anchor != null ? entity.Anchor.GetComponent<Sp01WorldItem>() : null;
            if (item != null)
            {
                // 落点已由宿主 object.spawn 的 Land 贴地并做位姿回读；不再二次挪动，保证 Harness 撤销摘要一致。
                Vector3 basePos = Sp01EntityRegistry.ToBase(item.transform.position);
                Debug.Log($"[V5SHELL] pulled subject={subjectId} entity={item.Id} base={basePos.ToString("F3")}");
            }
            return item;
        }

        string HandleNodeClick(string nodeId)
        {
            if (Canvas == null) return "V5：画布未就绪";
            Canvas.SelectNode(nodeId);
            if (!Canvas.TryGetNode(nodeId, out var node)) return "画布：节点不存在";
            if (node.kind == V5NodeKinds.Subject)
            {
                string entryId = node.subjectId;
                var entry = !string.IsNullOrEmpty(entryId) ? V5HarnessKernel.Shared.Vault.Find(ActiveProjectId(), entryId) : null;
                if (entry == null)
                {
                    var subjects = V5HarnessKernel.Shared.Vault.ListProject(ActiveProjectId());
                    for (int i = 0; i < subjects.Count; i++)
                        if (subjects[i].displayName == node.title) { entry = subjects[i]; break; }
                }
                if (entry == null) return "拉出失败：主体尚未登记";
                var item = SpawnSubjectViaKernel(entry, entry.id);
                if (item == null) return "拉出失败：" + entry.displayName + " 暂不可实例化";
                BindSubject(entry.id, item.gameObject);
                return "已从画布拉出 " + entry.displayName + " 到沙盘（贴地磁吸，可撤销）";
            }
            if (node.kind == V5NodeKinds.CameraShot) return StepIntoShot(node);
            return "画布：已选中 " + V5SpatialKit.KindLabel(node.kind) + " · " + node.title;
        }

        string StepIntoShot(V5CanvasNode node)
        {
            var rig = FindAnyObjectByType<Sp01ShotRig>();
            if (rig == null) return "走入镜头：缺少机位控制器";
            string cam = string.IsNullOrEmpty(node.camera) ? "A" : node.camera.Trim().ToUpperInvariant();
            if (cam != "A" && cam != "B") cam = "A";
            rig.Cut(cam, cam == "B" ? rig.bDuration : 0f);
            var site = m_Site != null ? m_Site : (m_Site = FindAnyObjectByType<Sp01OnSite>());
            if (site == null) return "走入镜头：缺少片场控制器";
            if (!site.Inside && !site.Enter()) return "走入镜头：进入 1:1 失败";
            var main = Camera.main;
            if (main != null && rig.filmCamera != null)
                main.transform.SetPositionAndRotation(rig.filmCamera.transform.position, rig.filmCamera.transform.rotation);
            return "走入机位 " + cam + " · 1:1 取景视角（点「回沙盘」退出）";
        }

        public bool ResolveTetherTarget(V5CanvasNode node, Vector3 nodeWorld, out Vector3 target)
        {
            target = Vector3.zero;
            if (node == null) return false;
            string proj = ActiveProjectId();
            switch (node.kind)
            {
                case V5NodeKinds.Subject:
                    if (!string.IsNullOrEmpty(node.subjectId) && m_SubjectBindings.TryGetValue(node.subjectId, out var bound)
                        && bound != null && bound.activeInHierarchy)
                    {
                        target = TopOf(bound.transform);
                        return true;
                    }
                    var entry = !string.IsNullOrEmpty(node.subjectId) ? V5HarnessKernel.Shared.Vault.Find(proj, node.subjectId) : null;
                    if (entry != null)
                    {
                        var item = FindWorldItemBySource(entry);
                        if (item != null)
                        {
                            m_SubjectBindings[entry.id] = item.gameObject;
                            target = TopOf(item.transform);
                            return true;
                        }
                    }
                    break;
                case V5NodeKinds.CameraShot:
                    var rig = FindAnyObjectByType<Sp01ShotRig>();
                    Transform camT = rig != null && rig.filmCamera != null ? rig.filmCamera.transform : null;
                    if (camT == null) camT = GameObject.Find("SP01ShotCam")?.transform;
                    if (camT != null) { target = camT.position; return true; }
                    break;
                case V5NodeKinds.Stage:
                    if (m_StageEntity != null && m_StageEntity.gameObject.activeInHierarchy)
                    {
                        target = TopOf(m_StageEntity.transform);
                        return true;
                    }
                    var anyParam = FindAnyObjectByType<V5ParametricEntity>();
                    if (anyParam != null) { target = TopOf(anyParam.transform); return true; }
                    break;
            }
            var stage = Sp01Root.Instance != null ? Sp01Root.Instance.Stage : null;
            if (stage != null)
            {
                target = stage.position + Vector3.up * 0.12f;
                return true;
            }
            return false;
        }

        static Vector3 TopOf(Transform t)
        {
            if (t == null) return Vector3.zero;
            var rs = t.GetComponentsInChildren<Renderer>(false);
            Bounds b = new Bounds(t.position, Vector3.zero);
            bool any = false;
            for (int i = 0; i < rs.Length; i++)
            {
                if (rs[i] == null) continue;
                if (!any) { b = rs[i].bounds; any = true; } else b.Encapsulate(rs[i].bounds);
            }
            if (!any) return t.position + Vector3.up * 0.10f;
            return new Vector3(b.center.x, b.max.y, b.center.z);
        }

        Vector3 FindFreeTableSpot() => FindSpot(0.40f, -0.27f, new[] { 0.40f, 0.24f, 0.08f, -0.08f, -0.24f, -0.40f, 0.42f, 0.26f, 0.10f, -0.06f, -0.22f, -0.38f },
            new[] { -0.27f, -0.27f, -0.27f, -0.27f, -0.27f, -0.27f, -0.02f, 0.06f, 0.10f, -0.04f, 0.06f, 0.02f });

        Vector3 FindStageSpot() => FindSpot(-0.24f, -0.26f, new[] { -0.24f, -0.08f, 0.08f, 0.24f, -0.24f, -0.08f },
            new[] { -0.26f, -0.26f, -0.26f, -0.26f, -0.10f, -0.10f });

        Vector3 FindSpot(float fallbackX, float fallbackZ, float[] xs, float[] zs)
        {
            var used = new List<Vector2>();
            var items = FindObjectsByType<Sp01WorldItem>(FindObjectsInactive.Exclude);
            for (int i = 0; i < items.Length; i++)
            {
                if (items[i] == null) continue;
                Vector3 lp = items[i].transform.localPosition;
                used.Add(new Vector2(lp.x, lp.z));
            }
            float bestScore = -1f;
            Vector2 best = new Vector2(fallbackX, fallbackZ);
            for (int i = 0; i < xs.Length; i++)
            {
                Vector2 c = new Vector2(xs[i], zs[i]);
                float min = 9f;
                for (int j = 0; j < used.Count; j++) min = Mathf.Min(min, Vector2.Distance(c, used[j]));
                if (min > bestScore) { bestScore = min; best = c; }
                if (min > 0.17f) { best = c; break; }
            }
            return new Vector3(best.x, 0.02f, best.y);
        }

        Color PrimaryPaletteColor(string proj)
        {
            var best = new Color(0.85f, 0.78f, 0.63f, 1f);
            float bestLum = -1f;
            var entries = V5HarnessKernel.Shared.Vault.ListProject(proj);
            for (int i = 0; i < entries.Count; i++)
            {
                var e = entries[i];
                if (e == null || e.paletteHex == null) continue;
                for (int j = 0; j < e.paletteHex.Count; j++)
                {
                    if (string.IsNullOrEmpty(e.paletteHex[j])) continue;
                    var c = V5SpatialKit.ParseColor(e.paletteHex[j], V5SpatialKit.Gold);
                    float lum = c.r * 0.299f + c.g * 0.587f + c.b * 0.114f;
                    if (lum > bestLum) { bestLum = lum; best = c; }
                }
            }
            return best;
        }

        V5ParametricSpec SandboxSpecFrom(V5ParametricSpec src)
        {
            var s = new V5ParametricSpec();
            string prim = src != null ? V5MeshPrimitives.Normalize(src.primitive) : V5MeshPrimitives.Box;
            s.primitive = prim;
            if (prim == V5MeshPrimitives.Cylinder)
            {
                s.radius = 0.10f; s.sizeX = 0.20f; s.sizeY = 0.22f; s.sizeZ = 0.20f; s.segments = 20;
                s.bevel = 0.012f; s.extrude = 0.03f;
            }
            else if (prim == V5MeshPrimitives.Arch)
            {
                s.sizeX = 0.26f; s.sizeY = 0.32f; s.sizeZ = 0.13f; s.segments = 16;
                s.bevel = 0.01f; s.extrude = 0.025f;
            }
            else if (prim == V5MeshPrimitives.Wall)
            {
                s.sizeX = 0.30f; s.sizeY = 0.20f; s.sizeZ = 0.07f; s.segments = 16;
                s.bevel = 0.01f; s.extrude = 0.02f;
            }
            else
            {
                s.sizeX = 0.21f; s.sizeY = 0.17f; s.sizeZ = 0.17f; s.segments = 16;
                s.bevel = 0.012f; s.extrude = 0.03f;
            }
            s.extrudeScale = 0.75f;
            s.arrayCount = src != null && src.arrayCount > 1 ? Mathf.Min(2, src.arrayCount) : 1;
            s.arraySpacing = s.sizeX * 0.95f;
            s.arrayAxis = "X";
            s.mirror = src != null && src.mirror;
            s.mirrorAxis = "X";
            s.mirrorOffset = s.sizeX * 0.5f;
            return s;
        }

        public V5ParametricEntity EnsureParametricFor(Sp01Piece piece)
        {
            if (piece == null) return null;
            var existing = piece.GetComponent<V5ParametricEntity>();
            if (existing != null) return existing;
            if (m_Converted.TryGetValue(piece, out var converted) && converted != null) return converted;
            var stage = Sp01Root.Instance != null ? Sp01Root.Instance.Stage : null;
            if (stage == null) return null;
            Bounds b = new Bounds(piece.transform.position, Vector3.one * 0.12f);
            var rs = piece.GetComponentsInChildren<Renderer>(false);
            bool any = false;
            for (int i = 0; i < rs.Length; i++)
            {
                if (rs[i] == null) continue;
                if (!any) { b = rs[i].bounds; any = true; } else b.Encapsulate(rs[i].bounds);
            }
            float scale = Mathf.Max(0.01f, stage.lossyScale.x);
            Vector3 localSize = b.size / scale;
            var spec = SandboxSpecFrom(null);
            spec.sizeX = Mathf.Clamp(localSize.x, 0.12f, 0.30f);
            spec.sizeY = Mathf.Clamp(localSize.y, 0.12f, 0.28f);
            spec.sizeZ = Mathf.Clamp(localSize.z, 0.12f, 0.30f);
            spec.arraySpacing = spec.sizeX * 0.95f;
            Vector3 basePos = Sp01EntityRegistry.ToBase(b.center);
            basePos.y = 0.018f;
            float yaw = Sp01EntityRegistry.BaseRotation(piece.transform).eulerAngles.y;
            var entity = V5ParametricEntity.Create(stage, piece.name + "·参数体",
                "user.prop.v5_" + Guid.NewGuid().ToString("N").Substring(0, 8),
                spec, PrimaryPaletteColor(ActiveProjectId()), basePos, yaw);
            bool wasActive = piece.gameObject.activeSelf;
            piece.gameObject.SetActive(false);
            m_Converted[piece] = entity;
            PushUndo(entity.EntityId, () =>
            {
                if (entity != null) entity.gameObject.SetActive(false);
                if (piece != null) piece.gameObject.SetActive(wasActive);
                m_Converted.Remove(piece);
                if (Inspector != null) Inspector.Bind(piece, null);
            });
            return entity;
        }

        public void SetSnapMode(V5SnapLevel mode)
        {
            SnapMode = mode;
            V5GameSettings.SnapIndex = V5GameSettings.SnapIndexOf(mode);
        }

        public void PushUndo(string targetId, Action undoAction)
        {
            if (undoAction == null) return;
            try
            {
                Sp01HarnessExecutor.Shared.State.PushUndo(new HarnessUndoStep
                {
                    requestId = "",
                    tool = "v5.studio",
                    targetId = targetId ?? "",
                    expectedVersionAfterAgent = "",
                    undoAction = undoAction
                });
            }
            catch (Exception e) { Debug.LogWarning("[V5SHELL] push undo failed " + e.GetType().Name); }
        }

        public string UndoLastStep()
        {
            bool ok = V5HarnessKernel.Shared.UndoLastStep(out string detail);
            LastNote = ok ? "撤销：" + detail : "撤销：" + detail;
            if (Inspector != null && Inspector.Visible) Inspector.Refresh();
            return LastNote;
        }
    }
}
