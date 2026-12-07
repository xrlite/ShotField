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
        private Button _pathToolsButton;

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

        private void BuildPage2TabletopRoam(Transform p)
        {
            EnsureControllers();
            RuntimeUiFactory.CreateTmpLabel(p, "RoamInfo",
                "选演员后点地面。绿色可走，红色不可达。", (int)SpatialUiKit.Caption, new Vector2(-130f, 88f),
                new Vector2(510f, 34f), SpatialUiKit.TextSecondary).alignment = TextAlignmentOptions.MidlineLeft;
            CreateDockButton(p, "ShrinkTabletopBtn", "缩小沙盘", new Vector2(-324f, 24f),
                new Vector2(132f, SpatialUiKit.MinTouchHeight), SpatialUiKit.Emphasis.Ghost,
                () => { if (FindAnyObjectByType<TabletopDirector>()?.ZoomTabletop(0.8f) != true) SetStatus("请先打开沙盘"); });
            CreateDockButton(p, "EnlargeTabletopBtn", "放大沙盘", new Vector2(-182f, 24f),
                new Vector2(132f, SpatialUiKit.MinTouchHeight), SpatialUiKit.Emphasis.Ghost,
                () => { if (FindAnyObjectByType<TabletopDirector>()?.ZoomTabletop(1.25f) != true) SetStatus("请先打开沙盘"); });
            CreateDockButton(p, "GenSceneBtn", "准备关键道具", new Vector2(-8f, 24f),
                new Vector2(198f, SpatialUiKit.MinTouchHeight), SpatialUiKit.Emphasis.Secondary,
                async () =>
                {
                    SetStatus(string.Empty);
                    SetStatus(await _assembler.GenerateOrSpawnScenePropAsync(null, _localStoryOnly));
                });
            CreateDockButton(p, "ToggleRoamBtn", "演员自由走位", new Vector2(236f, 24f),
                new Vector2(268f, SpatialUiKit.MinTouchHeight), SpatialUiKit.Emphasis.Secondary,
                () => { bool on = _roam.ToggleFreeRoam(); SetStatus($"演员自由走位已{(on ? "开启" : "暂停")}"); });
            CreateDockButton(p, "Enter1to1Btn", "进入 1:1 片场", new Vector2(0f, -58f),
                new Vector2(780f, SpatialUiKit.MinTouchHeight), SpatialUiKit.Emphasis.Primary,
                () =>
                {
                    var tabletop = FindAnyObjectByType<TabletopDirector>();
                    if (tabletop == null) { SetStatus("找不到 1:1 片场"); return; }
                    var transition = FindAnyObjectByType<StudioFadeTransition>();
                    if (transition != null) transition.TransitionTo(TabletopDirector.ScaleMode.Immersive1to1);
                    else tabletop.SwitchMode(TabletopDirector.ScaleMode.Immersive1to1);
                    SelectTab(2);
                });
            _pathToolsButton = CreateDockButton(p, "StagePathPointsBtn", "查看路径控制点",
                new Vector2(256f, 88f), new Vector2(256f, SpatialUiKit.MinTouchHeight),
                SpatialUiKit.Emphasis.Ghost, ShowStagePathPoints);
            _pathToolsButton.gameObject.SetActive(false);
        }

        private void ShowStagePathPoints()
        {
            var path = ActorContextBubble.FindStagePath();
            if (path == null || !ActorContextBubble.FocusPath(path))
            {
                SetStatus("当前舞台没有可用路径");
                return;
            }
            Close();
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
            UnbindCutawayLeak();
            ReleaseScriptPicker();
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
            RuntimeUiFactory.CreateTmpLabel(p, "PerfInfo",
                "选景别，或附身表演后拍下当前机位。", (int)SpatialUiKit.Caption, new Vector2(0f, 88f),
                new Vector2(780f, 34f), SpatialUiKit.TextSecondary).alignment = TextAlignmentOptions.MidlineLeft;
            CreateDockButton(p, "PresetWide", "全景交代", new Vector2(-294f, 24f),
                new Vector2(186f, SpatialUiKit.MinTouchHeight), SpatialUiKit.Emphasis.Ghost, () => SetStatus(_shooter.ApplyShotPreset(0)));
            CreateDockButton(p, "PresetTwo", "双人对话", new Vector2(-98f, 24f),
                new Vector2(186f, SpatialUiKit.MinTouchHeight), SpatialUiKit.Emphasis.Ghost, () => SetStatus(_shooter.ApplyShotPreset(1)));
            CreateDockButton(p, "PresetClose", "紧张特写", new Vector2(98f, 24f),
                new Vector2(186f, SpatialUiKit.MinTouchHeight), SpatialUiKit.Emphasis.Ghost, () => SetStatus(_shooter.ApplyShotPreset(2)));
            CreateDockButton(p, "PresetFollow", "跟拍主角", new Vector2(294f, 24f),
                new Vector2(186f, SpatialUiKit.MinTouchHeight), SpatialUiKit.Emphasis.Ghost, () => SetStatus(_shooter.ApplyShotPreset(3)));
            CreateDockButton(p, "PossessBtn", "附身表演 / 停止", new Vector2(-270f, -58f),
                new Vector2(236f, SpatialUiKit.MinTouchHeight), SpatialUiKit.Emphasis.Secondary,
                () => SetStatus(_perf.TogglePossessRecord()));
            CreateDockButton(p, "CaptureTakeBtn", "拍下当前机位", new Vector2(-22f, -58f),
                new Vector2(236f, SpatialUiKit.MinTouchHeight), SpatialUiKit.Emphasis.Primary,
                () => SetStatus(CaptureDirectorShot()));
            CreateDockButton(p, "RefinePoseBtn", "精修姿势", new Vector2(178f, -58f),
                new Vector2(150f, SpatialUiKit.MinTouchHeight), SpatialUiKit.Emphasis.Ghost, TogglePoseSheet);
            _moreLabel = CreateDockButton(p, "MoreBtn", "更多", new Vector2(324f, -58f),
                new Vector2(126f, SpatialUiKit.MinTouchHeight), SpatialUiKit.Emphasis.Ghost, ToggleMoreSheet)
                .GetComponentInChildren<TMP_Text>();
            BuildMoreSheet(p);
            BuildPoseSheet(p);
        }

        private void BuildPage4Timeline(Transform p)
        {
            RuntimeUiFactory.CreateTmpLabel(p, "TlInfo",
                "在时间轴上查看镜头，可按顺序播放整段。", (int)SpatialUiKit.Caption, new Vector2(0f, 88f),
                new Vector2(780f, 34f), SpatialUiKit.TextSecondary).alignment = TextAlignmentOptions.MidlineLeft;
            CreateDockButton(p, "OpenTlCardBtn", "打开专业剪辑台", new Vector2(-270f, -12f),
                new Vector2(236f, SpatialUiKit.MinTouchHeight), SpatialUiKit.Emphasis.Secondary,
                () =>
                {
                    var workspace = FindAnyObjectByType<ThreeCardWorkspace>();
                    if (workspace?.OpenPresentation(ThreeCardWorkspace.Presentation.Professional) != true)
                        SetStatus("请先完成当前录制或移动操作");
                });
            CreateDockButton(p, "PlayTlBtn", "顺序播放镜头", new Vector2(-14f, -12f),
                new Vector2(236f, SpatialUiKit.MinTouchHeight), SpatialUiKit.Emphasis.Primary,
                () => { FindAnyObjectByType<DirectorTimeline>()?.Play(); SetStatus("正在串联播放时间轴"); });
            CreateDockButton(p, "GoStep5Btn", "前往出片", new Vector2(242f, -12f),
                new Vector2(216f, SpatialUiKit.MinTouchHeight), SpatialUiKit.Emphasis.Ghost, () => SelectTab(4));
        }

        private void BuildPage5Export(Transform p)
        {
            EnsureControllers();
            var info = RuntimeUiFactory.CreateTmpLabel(p, "ExportInfo",
                string.IsNullOrEmpty(ExportMessage) ? "导出 16:9 视频，或保存参考包继续创作。" : ExportMessage,
                (int)SpatialUiKit.Caption, new Vector2(0f, 88f), new Vector2(780f, 34f), SpatialUiKit.TextSecondary);
            info.alignment = TextAlignmentOptions.MidlineLeft;
            CreateDockButton(p, "ExportVideoBtn", "导出 16:9 MP4", new Vector2(-264f, -12f),
                new Vector2(244f, SpatialUiKit.MinTouchHeight), SpatialUiKit.Emphasis.Primary,
                () => { Debug.Log("[UI-CLICK] ExportVideoBtn"); ExportDirectorVideo(info); });
            CreateDockButton(p, "ExportLocalBtn", "导出镜头参考包", new Vector2(-4f, -12f),
                new Vector2(244f, SpatialUiKit.MinTouchHeight), SpatialUiKit.Emphasis.Secondary,
                () => { ExportMessage = info.text = _export.ExportLocalReferencePackage(); SetStatus(""); });
            CreateDockButton(p, "SubmitAiBtn", "交给 AI 生成", new Vector2(252f, -12f),
                new Vector2(228f, SpatialUiKit.MinTouchHeight), SpatialUiKit.Emphasis.Ghost,
                async () => { SetStatus("正在连接生成服务…"); ExportMessage = info.text = await _export.SubmitOrPreviewSeedanceAsync(_assembler.ScenePrompt); SetStatus(""); });
        }

    }
}

