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
        private TMP_InputField _scriptField;
        private TMP_Text _breakdownInfo;
        private Button _parseScriptButton;

        public void OpenScriptInput(string scriptText, string infoHint = null)
        {
            OpenTab(0);
            if (_scriptField != null) _scriptField.text = scriptText ?? string.Empty;
            if (_breakdownInfo != null && !string.IsNullOrEmpty(infoHint)) _breakdownInfo.text = infoHint;
            if (!string.IsNullOrEmpty(infoHint)) SetStatus(infoHint);
        }

        private void EnsureControllers()
        {
            if (_assembler == null) _assembler = GetComponent<AiSceneAssemblerBridge>() ?? gameObject.AddComponent<AiSceneAssemblerBridge>();
            if (_roam == null) _roam = FindAnyObjectByType<ActorNpcRoamController>() ?? gameObject.AddComponent<ActorNpcRoamController>();
            if (_perf == null) _perf = GetComponent<ActorPerformancePanel>() ?? gameObject.AddComponent<ActorPerformancePanel>();
            if (_export == null) _export = GetComponent<ExportAndSeedancePanel>() ?? gameObject.AddComponent<ExportAndSeedancePanel>();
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
                "拆解剧本后查看时间、地点和人物", 24, new Vector2(0f, 18f), new Vector2(648f, 62f));
            _parseScriptButton = CreateDockButton(p, "ParseScriptBtn", "拆解剧本", new Vector2(-220f, -69f), new Vector2(200f, 48f),
                onClick: async () =>
                {
                    if (_assembler.IsAnalyzing) return;
                    _parseScriptButton.interactable = false;
                    SetStatus("正在拆解剧本…");
                    try { _breakdownInfo.text = await _assembler.AnalyzeScriptAsync(_scriptField.text); }
                    finally { _parseScriptButton.interactable = true; }
                    SetStatus(_breakdownInfo.text);
                });
            CreateDockButton(p, "GenSceneBtn", "生成道具", new Vector2(0f, -69f), new Vector2(200f, 48f),
                onClick: async () => { SetStatus("正在调用 AI 建景…"); _breakdownInfo.text = await _assembler.GenerateOrSpawnScenePropAsync(_assembler.ScenePrompt); SetStatus(_breakdownInfo.text); });
            CreateDockButton(p, "GoStep2Btn", "下一步：沙盘", new Vector2(220f, -69f), new Vector2(200f, 48f), TabActive, () => SelectTab(1));
        }

        private void BuildPage2TabletopRoam(Transform p)
        {
            EnsureControllers();
            var label = RuntimeUiFactory.CreateTmpLabel(p, "RoamInfo",
                "点选演员安排走位，或让演员在场景中自由走动。", 24, new Vector2(0f, 64f), new Vector2(648f, 58f));
            CreateDockButton(p, "ToggleRoamBtn", "演员自由走位", new Vector2(-220f, -24f), new Vector2(204f, 48f),
                onClick: () => { bool on = _roam.ToggleFreeRoam(); label.text = $"演员自由走位已{(on ? "开启" : "暂停")}"; SetStatus(label.text); });
            CreateDockButton(p, "MoveActorBtn", "指派演员走位", new Vector2(0f, -24f), new Vector2(204f, 48f),
                onClick: () => { SetStatus(_perf.TriggerActionKeyframe("walk")); });
            CreateDockButton(p, "Enter1to1Btn", "进入 1:1 拍摄", new Vector2(220f, -24f), new Vector2(204f, 48f), TabActive,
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
                "在 1:1 片场录下头手动作，或给演员添加动作。", 24, new Vector2(0f, 94f), new Vector2(648f, 52f));
            RuntimeUiFactory.CreateTmpLabel(p, "HandGuide", "动作录完后可以立即回放", 22, new Vector2(0f, 52f), new Vector2(648f, 34f));
            CreateDockButton(p, "SpeechLab", "语音转写 [测试]", new Vector2(0f, -112f), new Vector2(234f, 42f), onClick: ToggleSpeech);
            CreateDockButton(p, "PossessBtn", "附身录制／停止回放", new Vector2(-160f, 9f), new Vector2(278f, 48f), TabActive,
                () => { info.text = _perf.TogglePossessRecord(); SetStatus(info.text); });
            CreateDockButton(p, "CaptureTakeBtn", "保存当前机位", new Vector2(160f, 9f), new Vector2(278f, 48f), TabActive,
                () =>
                {
                    var workbench = FindAnyObjectByType<SpatialWorkbench>();
                    int before = workbench?.library?.Count ?? 0;
                    workbench?.CaptureCurrentViewToShot();
                    info.text = (workbench?.library?.Count ?? 0) > before
                        ? "已保存当前机位到分镜库" : "未保存机位，请检查摄影机";
                    SetStatus(info.text);
                });
            CreateDockButton(p, "KfWalkBtn", "走近", new Vector2(-246f, -52f), new Vector2(152f, 44f), onClick: () => SetStatus(_perf.TriggerActionKeyframe("walk")));
            CreateDockButton(p, "KfTurnBtn", "转身", new Vector2(-82f, -52f), new Vector2(152f, 44f), onClick: () => SetStatus(_perf.TriggerActionKeyframe("turn")));
            CreateDockButton(p, "KfGrabBtn", "拿取", new Vector2(82f, -52f), new Vector2(152f, 44f), onClick: () => SetStatus(_perf.TriggerActionKeyframe("grab")));
            CreateDockButton(p, "KfTalkBtn", "对话", new Vector2(246f, -52f), new Vector2(152f, 44f), onClick: () => SetStatus(_perf.TriggerActionKeyframe("talk")));
        }

        private void BuildPage4Timeline(Transform p)
        {
            RuntimeUiFactory.CreateTmpLabel(p, "TlInfo",
                "在时间轴上查看镜头，可按顺序播放整段。", 24, new Vector2(0f, 65f), new Vector2(648f, 58f));
            CreateDockButton(p, "OpenTlCardBtn", "打开／收起时间轴", new Vector2(-220f, -28f), new Vector2(214f, 48f), TabActive,
                () => { FindAnyObjectByType<ThreeCardWorkspace>()?.ToggleCard(ThreeCardWorkspace.TimelineId); SetStatus("已切换 5 轨时间轴大卡"); });
            CreateDockButton(p, "PlayTlBtn", "顺序播放镜头", new Vector2(0f, -28f), new Vector2(204f, 48f),
                onClick: () => { FindAnyObjectByType<DirectorTimeline>()?.Play(); SetStatus("正在串联播放时间轴"); });
            CreateDockButton(p, "GoStep5Btn", "下一步：导出", new Vector2(220f, -28f), new Vector2(204f, 48f), TabActive, () => SelectTab(4));
        }

        private void BuildPage5Export(Transform p)
        {
            EnsureControllers();
            var arkKey = RuntimeUiFactory.CreateTmpInputField(p, "ArkKeyInput", "", new Vector2(410f, 48f), 256);
            arkKey.contentType = TMP_InputField.ContentType.Password;
            arkKey.textComponent.fontSize = 23f;
            ((RectTransform)arkKey.transform).anchoredPosition = new Vector2(-112f, 89f);
            var placeholder = RuntimeUiFactory.CreateTmpLabel(arkKey.transform, "Placeholder",
                "输入生成服务密钥", 23, Vector2.zero, new Vector2(386f, 42f), new Color(0.76f, 0.79f, 0.82f, 1f));
            placeholder.alignment = TextAlignmentOptions.Left;
            arkKey.placeholder = placeholder;
            CreateDockButton(p, "SaveArkBtn", "保存密钥", new Vector2(220f, 89f), new Vector2(190f, 48f),
                onClick: () => { _export.SaveArkKey(arkKey.text); arkKey.text = ""; SetStatus(_export.LastStatus); });
            var info = RuntimeUiFactory.CreateTmpLabel(p, "ExportInfo",
                "保存镜头后，可导出护照和参考画面。", 26, new Vector2(0f, 17f), new Vector2(648f, 67f));
            CreateDockButton(p, "ExportLocalBtn", "导出镜头参考包", new Vector2(-160f, -70f), new Vector2(280f, 49f), TabActive,
                () => { info.text = _export.ExportLocalReferencePackage(); SetStatus(""); });
            CreateDockButton(p, "SubmitAiBtn", "交给 AI 生成", new Vector2(160f, -70f), new Vector2(280f, 49f),
                onClick: async () => { SetStatus("正在连接生成服务…"); info.text = await _export.SubmitOrPreviewSeedanceAsync(_assembler.ScenePrompt); SetStatus(""); });
        }
    }
}
