using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ShotField.RuntimeUI
{
    /// <summary>五步导演工作台的分页构建与事件绑定（行数拆分分部）。</summary>
    public sealed partial class DirectorDockPanel
    {
        private AiSceneAssemblerBridge _assembler;
        private ActorNpcRoamController _roam;
        private ActorPerformancePanel _perf;
        private ExportAndSeedancePanel _export;
        private CameraShootingConsole _shooter;
        private TMP_InputField _scriptField;
        private TMP_Text _breakdownInfo;
        private Button _parseScriptButton;

        public void OpenScriptInput(string scriptText, string infoHint = null)
        {
            OpenTab(0);
            if (_scriptField != null) _scriptField.text = scriptText ?? string.Empty;
            if (!string.IsNullOrEmpty(infoHint))
            {
                // 同一句提示只允许出现一处：优先页面内说明位，缺位时才落到状态栏。
                if (_breakdownInfo != null) { _breakdownInfo.text = infoHint; SetStatus(string.Empty); }
                else SetStatus(infoHint);
            }
        }

        private void EnsureControllers()
        {
            if (_assembler == null) _assembler = GetComponent<AiSceneAssemblerBridge>() ?? gameObject.AddComponent<AiSceneAssemblerBridge>();
            if (_roam == null) _roam = FindAnyObjectByType<ActorNpcRoamController>() ?? gameObject.AddComponent<ActorNpcRoamController>();
            if (_perf == null) _perf = GetComponent<ActorPerformancePanel>() ?? gameObject.AddComponent<ActorPerformancePanel>();
            if (_export == null) _export = GetComponent<ExportAndSeedancePanel>() ?? gameObject.AddComponent<ExportAndSeedancePanel>();
            if (_shooter == null) _shooter = GetComponent<CameraShootingConsole>() ?? gameObject.AddComponent<CameraShootingConsole>();
        }

        private void BuildPage1ScriptAndScene(Transform p)
        {
            EnsureControllers();
            _scriptField = RuntimeUiFactory.CreateTmpInputField(p, "DockScript",
                WelcomeHubProjectState.PendingScriptText, new Vector2(648f, 55f), 600);
            _scriptField.textComponent.fontSize = 24f;
            ((RectTransform)_scriptField.transform).anchoredPosition = new Vector2(0f, 90f);
            var ph = RuntimeUiFactory.CreateTmpLabel(_scriptField.transform, "Placeholder",
                "写下你的创意或剧本…",
                24, Vector2.zero, new Vector2(628f, 48f), new Color(0.76f, 0.79f, 0.82f, 1f));
            ph.alignment = TextAlignmentOptions.Left;
            _scriptField.placeholder = ph;
            _breakdownInfo = RuntimeUiFactory.CreateTmpLabel(p, "BreakdownInfo",
                "写下创意或剧本，拆出人物和镜头。未接入在线 AI 时使用本地提案。", 20, new Vector2(0f, 18f), new Vector2(648f, 62f));
            _parseScriptButton = CreateDockButton(p, "ParseScriptBtn", "拆解剧本", new Vector2(-220f, -69f), new Vector2(204f, 48f), TabActive,
                onClick: async () =>
                {
                    if (_assembler.IsAnalyzing) return;
                    _parseScriptButton.interactable = false;
                    SetStatus(string.Empty);
                    _breakdownInfo.text = "正在拆解剧本…";
                    try { _breakdownInfo.text = await _assembler.AnalyzeScriptAsync(_scriptField.text); }
                    finally { _parseScriptButton.interactable = true; }
                });
            CreateDockButton(p, "GenSceneBtn", "添加道具", new Vector2(0f, -69f), new Vector2(192f, 48f),
                onClick: async () =>
                {
                    SetStatus(string.Empty);
                    _breakdownInfo.text = "正在准备道具…";
                    _breakdownInfo.text = await _assembler.GenerateOrSpawnScenePropAsync(_assembler.ScenePrompt);
                });
            CreateDockButton(p, "GoStep2Btn", "前往摆场", new Vector2(220f, -69f), new Vector2(192f, 48f), null, () => SelectTab(1));
        }

        private void BuildPage2TabletopRoam(Transform p)
        {
            EnsureControllers();
            var label = RuntimeUiFactory.CreateTmpLabel(p, "RoamInfo",
                "选演员后点地面。绿色可走，红色不可达。", 24, new Vector2(0f, 64f), new Vector2(648f, 58f));
            CreateDockButton(p, "ToggleRoamBtn", "演员自由走位", new Vector2(-220f, -24f), new Vector2(204f, 48f),
                onClick: () => { bool on = _roam.ToggleFreeRoam(); label.text = $"演员自由走位已{(on ? "开启" : "暂停")}"; SetStatus(label.text); });
            CreateDockButton(p, "ShrinkTabletopBtn", "缩小沙盘", new Vector2(-52f, -24f), new Vector2(94f, 48f),
                onClick: () => { if (FindAnyObjectByType<TabletopDirector>()?.ZoomTabletop(0.8f) != true) SetStatus("请先打开沙盘"); });
            CreateDockButton(p, "EnlargeTabletopBtn", "放大沙盘", new Vector2(52f, -24f), new Vector2(94f, 48f),
                onClick: () => { if (FindAnyObjectByType<TabletopDirector>()?.ZoomTabletop(1.25f) != true) SetStatus("请先打开沙盘"); });
            CreateDockButton(p, "Enter1to1Btn", "进入 1:1 片场", new Vector2(220f, -24f), new Vector2(204f, 48f), null,
                () =>
                {
                    var tabletop = FindAnyObjectByType<TabletopDirector>();
                    if (tabletop == null) { SetStatus("找不到 1:1 片场"); return; }
                    var transition = FindAnyObjectByType<StudioFadeTransition>();
                    if (transition != null) transition.TransitionTo(TabletopDirector.ScaleMode.Immersive1to1);
                    else tabletop.SwitchMode(TabletopDirector.ScaleMode.Immersive1to1);
                    SelectTab(2);
                });
        }

        private PicoSpeechService _speech;
        private void ToggleSpeech()
        {
            if (_speech == null)
            {
                _speech = FindAnyObjectByType<PicoSpeechService>();
                if (_speech == null) _speech = gameObject.AddComponent<PicoSpeechService>();
                _speech.OnTranscriptionResult += ShowTranscript;
                _speech.OnSpeechErrorNotice += SetStatus;
            }
            if (_speech.IsMockMode) { SetStatus("本机未接通语音服务"); return; }
            if (_speech.IsListening) { _speech.StopListening(); SetStatus("已停止转写"); }
            else { _speech.StartListening(); SetStatus("请说话，再点一次可停止"); }
        }

        private void ShowTranscript(string words, bool final) => SetStatus(words);
        private void OnDestroy()
        {
            if (_speech == null) return;
            _speech.OnTranscriptionResult -= ShowTranscript;
            _speech.OnSpeechErrorNotice -= SetStatus;
        }

        private void ShowTracking()
        {
            var tracker = FindAnyObjectByType<SpatialTrackingCoordinator>();
            SetStatus("体感 " + (tracker != null && tracker.IsMotionTrackerActive ? "已启动" : "未启动"));
        }
        private void BuildPage3Performance(Transform p)
        {
            EnsureControllers();
            var info = RuntimeUiFactory.CreateTmpLabel(p, "PerfInfo",
                "一键选景别，或展开 1/2/3 机位与变焦拍摄。", 20, new Vector2(0f, 108f), new Vector2(648f, 36f));
            CreateDockButton(p, "PresetWide", "全景交代", new Vector2(-246f, 62f), new Vector2(148f, 38f), onClick: () => SetStatus(_shooter.ApplyShotPreset(0)));
            CreateDockButton(p, "PresetTwo", "双人对话", new Vector2(-82f, 62f), new Vector2(148f, 38f), onClick: () => SetStatus(_shooter.ApplyShotPreset(1)));
            CreateDockButton(p, "PresetClose", "紧张特写", new Vector2(82f, 62f), new Vector2(148f, 38f), onClick: () => SetStatus(_shooter.ApplyShotPreset(2)));
            CreateDockButton(p, "PresetFollow", "跟拍主角", new Vector2(246f, 62f), new Vector2(148f, 38f), onClick: () => SetStatus(_shooter.ApplyShotPreset(3)));
            CreateDockButton(p, "PossessBtn", "附身表演 / 停止", new Vector2(-160f, 10f), new Vector2(278f, 44f), null,
                () => { info.text = _perf.TogglePossessRecord(); SetStatus(info.text); });
            CreateDockButton(p, "CaptureTakeBtn", "拍下当前机位", new Vector2(160f, 10f), new Vector2(278f, 44f), TabActive,
                () =>
                {
                    info.text = CaptureDirectorShot();
                    SetStatus(info.text);
                });
            CreateDockButton(p, "Cam1Btn", "1号机位", new Vector2(-246f, -44f), new Vector2(148f, 38f), onClick: () => SetStatus(_shooter.SelectCameraSlot(0)));
            CreateDockButton(p, "Cam2Btn", "2号机位", new Vector2(-82f, -44f), new Vector2(148f, 38f), onClick: () => SetStatus(_shooter.SelectCameraSlot(1)));
            CreateDockButton(p, "Cam3Btn", "3号机位", new Vector2(82f, -44f), new Vector2(148f, 38f), onClick: () => SetStatus(_shooter.SelectCameraSlot(2)));
            CreateDockButton(p, "GridBtn", "监看与三分线", new Vector2(246f, -44f), new Vector2(148f, 38f), onClick: ToggleDirectorGrid);
            CreateDockButton(p, "StyleBtn", "拍法切换", new Vector2(-246f, -94f), new Vector2(148f, 38f), onClick: () => SetStatus(_shooter.CycleShootStyle()));
            CreateDockButton(p, "ZoomBtn", "焦距变焦", new Vector2(-82f, -94f), new Vector2(148f, 38f), onClick: () => SetStatus(_shooter.CycleFocalLength()));
            CreateDockButton(p, "DofBtn", "景深虚焦", new Vector2(82f, -94f), new Vector2(148f, 38f), onClick: () => SetStatus(_shooter.ToggleDepthOfField()));
            CreateDockButton(p, "SpeechLab", "语音记录", new Vector2(246f, -94f), new Vector2(148f, 38f), onClick: ToggleSpeech);
        }

        private void BuildPage4Timeline(Transform p)
        {
            RuntimeUiFactory.CreateTmpLabel(p, "TlInfo",
                "在时间轴上查看镜头，可按顺序播放整段。", 24, new Vector2(0f, 65f), new Vector2(648f, 58f));
            CreateDockButton(p, "OpenTlCardBtn", "打开／收起时间轴", new Vector2(-220f, -28f), new Vector2(214f, 48f), null,
                () =>
                {
                    var workspace = FindAnyObjectByType<ThreeCardWorkspace>();
                    var card = workspace != null ? workspace.GetCard(ThreeCardWorkspace.TimelineId) : null;
                    if (card == null) return;
                    workspace.ToggleCard(ThreeCardWorkspace.TimelineId);
                    var timeline = card.GetComponent<TimelineCardView>();
                    SetStatus(TimelineStatusText(card.IsOpen, timeline));
                });
            CreateDockButton(p, "PlayTlBtn", "顺序播放镜头", new Vector2(0f, -28f), new Vector2(204f, 48f), TabActive,
                onClick: () => { FindAnyObjectByType<DirectorTimeline>()?.Play(); SetStatus("正在串联播放时间轴"); });
            CreateDockButton(p, "GoStep5Btn", "前往出片", new Vector2(220f, -28f), new Vector2(204f, 48f), null, () => SelectTab(4));
        }

        private void BuildPage5Export(Transform p)
        {
            EnsureControllers();
            var info = RuntimeUiFactory.CreateTmpLabel(p, "ExportInfo",
                "导出 16:9 视频，或保存参考包继续创作。", 22, new Vector2(0f, 47f), new Vector2(648f, 67f));
            CreateDockButton(p, "ExportVideoBtn", "导出 16:9 MP4", new Vector2(-220f, -70f), new Vector2(204f, 49f), TabActive,
                () => ExportDirectorVideo(info));
            CreateDockButton(p, "ExportLocalBtn", "导出镜头参考包", new Vector2(0f, -70f), new Vector2(204f, 49f), null,
                () => { info.text = _export.ExportLocalReferencePackage(); SetStatus(""); });
            CreateDockButton(p, "SubmitAiBtn", "交给 AI 生成", new Vector2(220f, -70f), new Vector2(204f, 49f),
                onClick: async () => { SetStatus("正在连接生成服务…"); info.text = await _export.SubmitOrPreviewSeedanceAsync(_assembler.ScenePrompt); SetStatus(""); });
        }

        /// <summary>
        /// B2：原文案用 VisibleTrackCount，而它只数行引用非空（BuildLayerTracks 恒建 5 行）→ 永远「5 轨」，
        /// 按下去无论有没有内容都报成功。现改为真实段数 + 有内容行数，0 段直说未载入。
        /// </summary>
        private static string TimelineStatusText(bool open, TimelineCardView timeline)
        {
            if (!open || timeline == null) return "已收起时间轴";
            if (timeline.ClipCount <= 0) return "时间轴未载入分镜";
            return $"已展开 {timeline.ClipCount} 段 · 有内容 {timeline.TrackRowWithClipCount}/{timeline.ActiveTrackCount} 轨";
        }
    }
}
