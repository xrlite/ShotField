using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ShotField.RuntimeUI
{
    public sealed partial class DirectorDockPanel
    {
        private bool _localStoryOnly;
        private TMP_Text _localStoryModeLabel;

        private void BuildPage1ScriptAndScene(Transform p)
        {
            EnsureControllers();
            _scriptField = RuntimeUiFactory.CreateTmpInputField(p, "DockScript",
                TmpGlyph.Safe(WelcomeHubProjectState.PendingScriptText), new Vector2(648f, 116f), 20000);
            // 长剧本要能在框内折行滚动，而不是一行画到天上；18px 仍高于关键 HUD 16px 下限。
            _scriptField.lineType = TMP_InputField.LineType.MultiLineNewline;
            _scriptField.textComponent.fontSize = 18f;
            _scriptField.textComponent.alignment = TextAlignmentOptions.TopLeft;
            ((RectTransform)_scriptField.transform).anchoredPosition = new Vector2(0f, 92f);
            _scriptField.textComponent.overflowMode = TextOverflowModes.Masking;
            var ph = RuntimeUiFactory.CreateTmpLabel(_scriptField.transform, "Placeholder",
                "写下你的创意或剧本…",
                20, Vector2.zero, new Vector2(628f, 48f), new Color(0.76f, 0.79f, 0.82f, 1f));
            ph.alignment = TextAlignmentOptions.Left;
            _scriptField.placeholder = ph;
            _breakdownInfo = RuntimeUiFactory.CreateTmpLabel(p, "BreakdownInfo",
                "写下创意或剧本，拆出人物和镜头。未接入在线 AI 时使用本地提案。", 17, new Vector2(0f, -4f), new Vector2(648f, 62f));
            _breakdownInfo.overflowMode = TextOverflowModes.Ellipsis;
            _breakdownInfo.alignment = TextAlignmentOptions.TopLeft;
            // 拆解结果同样可能很长，加裁切避免压到按钮行上。
            if (_breakdownInfo.GetComponent<RectMask2D>() == null) _breakdownInfo.gameObject.AddComponent<RectMask2D>();
            var localOnly = CreateDockButton(p, "LocalStoryModeBtn", "仅用本地：关", new Vector2(-220f, -58f),
                new Vector2(204f, 44f), null, () =>
                {
                    _localStoryOnly = !_localStoryOnly;
                    _localStoryModeLabel.text = _localStoryOnly ? "仅用本地：开" : "仅用本地：关";
                });
            _localStoryModeLabel = localOnly.GetComponentInChildren<TMP_Text>();
            CreateDockButton(p, "SaveStoryBtn", "保存项目", new Vector2(0f, -58f), new Vector2(192f, 44f),
                onClick: () =>
                {
                    if (string.IsNullOrWhiteSpace(_scriptField.text)) { SetStatus("先写下一句故事"); return; }
                    WelcomeHubProjectState.SaveProjectMetadata(_scriptField.text, WelcomeHubProjectState.IsNonInteriorScope);
                    SetStatus("项目已保存");
                });
            _parseScriptButton = CreateDockButton(p, "ParseScriptBtn", "拆解剧本", new Vector2(-220f, -116f), new Vector2(204f, 48f), TabActive,
                onClick: async () =>
                {
                    if (_assembler.IsAnalyzing) return;
                    _parseScriptButton.interactable = false;
                    SetStatus(string.Empty);
                    _breakdownInfo.text = "正在拆解剧本…";
                    try { _breakdownInfo.text = await _assembler.AnalyzeScriptAsync(_scriptField.text, _localStoryOnly); }
                    finally { _parseScriptButton.interactable = true; }
                });
            CreateDockButton(p, "GenSceneBtn", "准备关键道具", new Vector2(0f, -116f), new Vector2(192f, 48f),
                onClick: async () =>
                {
                    SetStatus(string.Empty);
                    _breakdownInfo.text = "正在准备道具…";
                    _breakdownInfo.text = await _assembler.GenerateOrSpawnScenePropAsync(null, _localStoryOnly);
                });
            CreateDockButton(p, "GoStep2Btn", "前往摆场", new Vector2(220f, -116f), new Vector2(192f, 48f), null, () => SelectTab(1));
        }
    }
}
