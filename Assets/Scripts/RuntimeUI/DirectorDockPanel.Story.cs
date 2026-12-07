using ShotField.Import;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ShotField.RuntimeUI
{
    public sealed partial class DirectorDockPanel
    {
        private bool _localStoryOnly;
        private TMP_Text _localStoryModeLabel;
        private GameObject _scriptImportSheet;
        private string _importingProject;

        private void BuildPage1ScriptAndScene(Transform p)
        {
            EnsureControllers();
            // 2026-12-05（视觉重做）：输入框占满内容宽、只留一行状态文案，四个动作按「一个主操作 + 三个次要」排。
            // 2026-12-05（视觉重做）：输入框本体改成透明，外面套一张圆角卡片，视觉上不再是纯黑矩形。
            var fieldCard = SpatialUiKit.Surface(p, "ScriptCard", new Vector2(0f, 58f), new Vector2(780f, 102f),
                SpatialUiKit.CornerControl, SpatialUiKit.Card, border: true, shadow: false,
                useGlass: true, role: SpatialUiKit.TokenRole.Card);
            fieldCard.GetComponent<Image>().raycastTarget = false;
            _scriptField = RuntimeUiFactory.CreateTmpInputField(fieldCard.transform, "DockScript",
                TmpGlyph.Safe(WelcomeHubProjectState.PendingScriptText), new Vector2(756f, 86f), 20000);
            ((RectTransform)_scriptField.transform).anchoredPosition = Vector2.zero;
            _scriptField.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0f);
            _scriptField.lineType = TMP_InputField.LineType.MultiLineNewline;
            _scriptField.textComponent.fontSize = SpatialUiKit.Caption;
            _scriptField.textComponent.alignment = TextAlignmentOptions.TopLeft;
            _scriptField.textComponent.overflowMode = TextOverflowModes.Masking;
            var ph = RuntimeUiFactory.CreateTmpLabel(_scriptField.transform, "Placeholder",
                "写下你的创意或剧本…",
                (int)SpatialUiKit.Caption, Vector2.zero, new Vector2(716f, 48f), SpatialUiKit.TextSecondary);
            ph.alignment = TextAlignmentOptions.Left;
            _scriptField.placeholder = ph;
            _breakdownInfo = RuntimeUiFactory.CreateTmpLabel(p, "BreakdownInfo",
                "写下创意或剧本，拆出人物和镜头。", (int)SpatialUiKit.Caption, new Vector2(0f, -12f),
                new Vector2(780f, 32f), SpatialUiKit.TextSecondary);
            _breakdownInfo.overflowMode = TextOverflowModes.Ellipsis;
            _breakdownInfo.alignment = TextAlignmentOptions.MidlineLeft;
            if (_breakdownInfo.GetComponent<RectMask2D>() == null) _breakdownInfo.gameObject.AddComponent<RectMask2D>();
            _parseScriptButton = CreateDockButton(p, "ParseScriptBtn", "拆解剧本", new Vector2(-296f, -68f),
                new Vector2(188f, SpatialUiKit.MinTouchHeight), SpatialUiKit.Emphasis.Primary,
                async () =>
                {
                    if (_assembler.IsAnalyzing) return;
                    _parseScriptButton.interactable = false;
                    SetStatus(string.Empty);
                    _breakdownInfo.text = "正在拆解剧本…";
                    try { _breakdownInfo.text = await _assembler.AnalyzeScriptAsync(_scriptField.text, _localStoryOnly); }
                    finally { _parseScriptButton.interactable = true; }
                });
            CreateDockButton(p, "OpenAssetDrawer", "剧本 / 资产", new Vector2(84f, -68f),
                new Vector2(198f, SpatialUiKit.MinTouchHeight), SpatialUiKit.Emphasis.Secondary,
                () =>
                {
                    var workspace = FindAnyObjectByType<ThreeCardWorkspace>();
                    if (workspace == null) return;
                    Close();
                    workspace.ShowCard(ThreeCardWorkspace.DrawerId);
                });
            CreateDockButton(p, "GoStep2Btn", "前往摆场", new Vector2(288f, -68f),
                new Vector2(204f, SpatialUiKit.MinTouchHeight), SpatialUiKit.Emphasis.Ghost, () => SelectTab(1));
            CreateDockButton(p, "ImportScriptBtn", "导入剧本", new Vector2(-110f, -68f),
                new Vector2(168f, SpatialUiKit.MinTouchHeight), SpatialUiKit.Emphasis.Secondary,
                () => _scriptImportSheet.SetActive(true));
            BuildScriptImportSheet(p);
            var localOnly = CreateDockButton(p, "LocalStoryModeBtn", "仅本地：关", new Vector2(326f, -68f),
                new Vector2(116f, SpatialUiKit.MinTouchHeight), SpatialUiKit.Emphasis.Ghost,
                () =>
                {
                    _localStoryOnly = !_localStoryOnly;
                    _localStoryModeLabel.text = _localStoryOnly ? "仅本地：开" : "仅本地：关";
                });
            _localStoryModeLabel = localOnly.GetComponentInChildren<TMP_Text>();
            _localStoryModeLabel.fontSize = SpatialUiKit.Caption;
            localOnly.gameObject.SetActive(false);
        }

        private void BuildScriptImportSheet(Transform page)
        {
            _scriptImportSheet = SpatialUiKit.Surface(page, "ScriptImportSheet", Vector2.zero,
                new Vector2(780f, 200f), SpatialUiKit.CornerCard, SpatialUiKit.Card, border: true, shadow: true,
                useGlass: true, role: SpatialUiKit.TokenRole.Card);
            _scriptImportSheet.GetComponent<Image>().raycastTarget = true;
            RuntimeUiFactory.CreateTmpLabel(_scriptImportSheet.transform, "ScriptImportHint",
                "导入后可预览和修改。点「拆解剧本」才开始分析。",
                (int)SpatialUiKit.Caption, new Vector2(0f, 44f), new Vector2(720f, 36f), SpatialUiKit.TextPrimary);
            CreateDockButton(_scriptImportSheet.transform, "PasteScriptBtn", "从剪贴板粘贴",
                new Vector2(-240f, -34f), new Vector2(224f, SpatialUiKit.MinTouchHeight),
                SpatialUiKit.Emphasis.Secondary, PasteScript);
            CreateDockButton(_scriptImportSheet.transform, "PickScriptBtn", "选择本地文件",
                new Vector2(0f, -34f), new Vector2(224f, SpatialUiKit.MinTouchHeight),
                SpatialUiKit.Emphasis.Secondary, PickScript);
            CreateDockButton(_scriptImportSheet.transform, "CancelScriptImportBtn", "返回",
                new Vector2(240f, -34f), new Vector2(224f, SpatialUiKit.MinTouchHeight),
                SpatialUiKit.Emphasis.Ghost, () => _scriptImportSheet.SetActive(false));
            _scriptImportSheet.SetActive(false);
            DockBackLayer.Register(() => _scriptImportSheet != null && _scriptImportSheet.activeInHierarchy,
                () => _scriptImportSheet.SetActive(false));
        }

        private void PasteScript()
        {
            if (AppendImportedScript(GUIUtility.systemCopyBuffer, "剪贴板没有可用的剧本文字"))
                _scriptImportSheet.SetActive(false);
        }

        private void PickScript()
        {
#if UNITY_EDITOR
            string[] filters = { "剧本文件", "txt,md,docx,pdf" };
            string path = UnityEditor.EditorUtility.OpenFilePanelWithFilters("选择剧本文件", string.Empty, filters);
            if (!string.IsNullOrEmpty(path)) CompleteScriptImport(path);
#elif UNITY_ANDROID
            if (_importingProject != null) return;
            string receiverName = AndroidScriptFileBridge.PickerGameObject;
            var receiver = GameObject.Find(receiverName);
            if (receiver == null) receiver = DontSaveMarker.New(receiverName);
            if (receiver.GetComponent<ScriptImportReceiver>() == null)
                receiver.AddComponent<ScriptImportReceiver>();
            _importingProject = WelcomeHubProjectState.CurrentProjectId;
            ScriptImportReceiver.UriResolved += OnScriptDocumentPicked;
            ScriptImportReceiver.PickFailed += OnScriptDocumentFailed;
            if (!AndroidScriptFileBridge.OpenPicker()) OnScriptDocumentFailed("当前设备无法打开文件选择器");
#else
            SetStatus("此平台可从剪贴板导入剧本");
#endif
        }

        private void OnScriptDocumentPicked(string path)
        {
            string project = _importingProject;
            ReleaseScriptPicker();
            if (project == WelcomeHubProjectState.CurrentProjectId && _scriptImportSheet != null &&
                _scriptImportSheet.activeInHierarchy)
                CompleteScriptImport(path);
        }

        private void OnScriptDocumentFailed(string reason)
        {
            ReleaseScriptPicker();
            Debug.LogWarning("[ScriptImport] " + reason);
            SetStatus(reason.IndexOf("cancel", System.StringComparison.OrdinalIgnoreCase) >= 0
                ? "已取消选择文件" : "暂时无法读取剧本文件");
        }

        private void ReleaseScriptPicker()
        {
            if (_importingProject == null) return;
            ScriptImportReceiver.UriResolved -= OnScriptDocumentPicked;
            ScriptImportReceiver.PickFailed -= OnScriptDocumentFailed;
            _importingProject = null;
        }

        private void CompleteScriptImport(string path)
        {
            ScriptImportResult result;
            try { result = new ScriptImporterRouter().Import(path); }
            catch (System.Exception ex)
            {
                Debug.LogWarning("[ScriptImport] " + ex.Message);
                SetStatus("暂时无法读取剧本文件");
                return;
            }
            if (!result.Success || result.Status != ScriptImportStatus.PendingConfirmation)
            {
                Debug.LogWarning("[ScriptImport] " + result.FailureReason);
                SetStatus(result.Status == ScriptImportStatus.NeedsOcr
                    ? "这份 PDF 没有可读取的文字" : "未导入，请选择有文字的受支持文件");
                return;
            }
            if (AppendImportedScript(result.PlainText, "文件没有可用的剧本文字"))
                _scriptImportSheet.SetActive(false);
        }

        private bool AppendImportedScript(string imported, string emptyMessage)
        {
            if (_assembler.IsAnalyzing) { SetStatus("请等当前剧本拆解结束"); return false; }
            if (string.IsNullOrWhiteSpace(imported)) { SetStatus(emptyMessage); return false; }
            string existing = _scriptField.text;
            string draft = string.IsNullOrWhiteSpace(existing) ? imported.Trim() : existing + "\n\n" + imported.Trim();
            if (draft.Length > _scriptField.characterLimit)
            {
                SetStatus($"导入后会超过 {_scriptField.characterLimit} 字符，已保留当前剧本");
                return false;
            }
            _scriptField.SetTextWithoutNotify(draft);
            _breakdownInfo.text = "文字已导入，可先预览修改，再点「拆解剧本」。";
            SetStatus(string.Empty);
            return true;
        }
    }
}
