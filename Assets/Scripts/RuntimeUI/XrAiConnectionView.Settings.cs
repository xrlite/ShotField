using ShotField.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ShotField.RuntimeUI
{
    public sealed partial class XrAiConnectionView
    {
        private static readonly string[] ProviderIds = { "deepseek", "openai", "custom" };
        private static readonly string[] ProviderNames = { "DeepSeek", "OpenAI", "自定义" };
        private static readonly string[] ProviderEndpoints =
        {
            "https://api.deepseek.com/chat/completions",
            "https://api.openai.com/v1/chat/completions",
            ""
        };
        private static readonly string[] ProviderModels = { "deepseek-chat", "gpt-4o-mini", "" };

        private TMP_InputField _endpoint, _model, _key, _script;
        private TMP_InputField _tripoEndpoint, _tripoBalance, _tripoKey;
        private TMP_Text _status, _keyHint, _tripoKeyHint, _tripoStatus;
        private GameObject _llmGroup, _tripoGroup, _llmAdvanced, _tripoAdvanced;
        private Button _llmTab, _tripoTab, _comfortTab;
        private GameObject _comfortGroup;
        private readonly Button[] _providerButtons = new Button[3];
        private int _serviceTab, _providerIndex;
        private bool _jsonMode = true, _clearLlmKey, _clearTripoKey, _busy;

        private void BuildSettings()
        {
            var root = _settings.transform;
            var title = RuntimeUiFactory.CreateTmpLabel(root, "Title", "设置", (int)SpatialUiKit.Title,
                new Vector2(-140f, 272f), new Vector2(380f, 44f), SpatialUiKit.TextPrimary);
            title.fontStyle = FontStyles.Bold;
            title.alignment = TextAlignmentOptions.MidlineLeft;
            var closeBtn = SpatialUiKit.Button(root, "CloseSettingsBtn", "收起", new Vector2(276f, 272f),
                new Vector2(112f, SpatialUiKit.MinTouchHeight), SpatialUiKit.Emphasis.Ghost, Close);
            var closeTxt = closeBtn.GetComponentInChildren<TMP_Text>();
            if (closeTxt != null) closeTxt.fontSize = SpatialUiKit.Subtitle;

            _llmTab = SpatialUiKit.Chip(root, "LlmTab", "大模型", true, new Vector2(-224f, 210f),
                new Vector2(216f, SpatialUiKit.MinTouchHeight), () => SetServiceTab(0));
            _tripoTab = SpatialUiKit.Chip(root, "TripoTab", "3D 资产", false, new Vector2(0f, 210f),
                new Vector2(216f, SpatialUiKit.MinTouchHeight), () => SetServiceTab(1));
            _comfortTab = SpatialUiKit.Chip(root, "ComfortTab", "舒适与视角", false, new Vector2(224f, 210f),
                new Vector2(216f, SpatialUiKit.MinTouchHeight), () => SetServiceTab(2));
            SpatialUiKit.Divider(root, 174f, 664f);

            BuildLlmGroup(root);
            BuildTripoGroup(root);
            _comfortGroup = CreateGroup(root, "ComfortGroup");
            SpatialUiKit.SectionHeader(_comfortGroup.transform, "WristLabel", "掌心菜单使用哪只手",
                new Vector2(0f, 138f), 664f);
            SpatialUiKit.Toggle(_comfortGroup.transform, "PreferRightWrist", "使用右手掌心",
                PalmMenuController.PrefersRightWrist, new Vector2(0f, 70f),
                new Vector2(420f, SpatialUiKit.MinTouchHeight), PalmMenuController.SetWristPreference);
            SetServiceTab(0);
        }

        private void BuildLlmGroup(Transform root)
        {
            _llmGroup = CreateGroup(root, "LlmGroup");
            SpatialUiKit.SectionHeader(_llmGroup.transform, "ProviderLabel", "AI 服务商", new Vector2(0f, 146f), 664f);
            for (int i = 0; i < ProviderIds.Length; i++)
            {
                int idx = i;
                _providerButtons[i] = SpatialUiKit.Chip(_llmGroup.transform, "Provider_" + ProviderIds[i],
                    ProviderNames[i], false, new Vector2(-224f + i * 224f, 98f),
                    new Vector2(212f, SpatialUiKit.MinTouchHeight), () => SelectProvider(idx));
            }
            _key = SpatialUiKit.InputCard(_llmGroup.transform, "LlmKey", "服务密钥", "留空不修改",
                new Vector2(-68f, 32f), new Vector2(528f, SpatialUiKit.MinTouchHeight), 256, secret: true);
            var clearKey = SpatialUiKit.Button(_llmGroup.transform, "ClearLlmKey", "清除密钥",
                new Vector2(268f, 32f), new Vector2(128f, SpatialUiKit.MinTouchHeight), SpatialUiKit.Emphasis.Ghost,
                () => { _clearLlmKey = true; _key.text = ""; _keyHint.text = "保存后将清除当前密钥"; });
            var clearTxt = clearKey.GetComponentInChildren<TMP_Text>();
            if (clearTxt != null) clearTxt.fontSize = SpatialUiKit.Caption;

            _keyHint = RuntimeUiFactory.CreateTmpLabel(_llmGroup.transform, "KeyHint", "",
                (int)SpatialUiKit.Caption, new Vector2(0f, -10f), new Vector2(664f, 26f), SpatialUiKit.TextSecondary);
            _keyHint.alignment = TextAlignmentOptions.MidlineLeft;

            CreateAction(_llmGroup.transform, "SaveLlm", "保存设置", -224f, -54f, 212f,
                SpatialUiKit.Emphasis.Primary, SaveSettings);
            CreateAction(_llmGroup.transform, "TestLlm", "测试连接", 0f, -54f, 212f,
                SpatialUiKit.Emphasis.Secondary, () => Run(false));
            CreateAction(_llmGroup.transform, "GenerateLlm", "生成提案", 224f, -54f, 212f,
                SpatialUiKit.Emphasis.Secondary, () => Run(true));

            _script = SpatialUiKit.InputCard(_llmGroup.transform, "Script", "提案剧本", "写下简短剧情…",
                new Vector2(0f, -122f), new Vector2(664f, SpatialUiKit.MinTouchHeight), 800);
            _script.text = "内景 客厅：主角把关键道具放到茶几上，另一人走近，两人隔着茶几对话。";

            var advBtn = SpatialUiKit.Button(_llmGroup.transform, "LlmAdvancedBtn", "高级设置 · 地址与模型",
                new Vector2(0f, -190f), new Vector2(360f, SpatialUiKit.MinTouchHeight),
                SpatialUiKit.Emphasis.Ghost, () => ToggleLlmAdvanced(true));
            var advTxt = advBtn.GetComponentInChildren<TMP_Text>();
            if (advTxt != null) advTxt.fontSize = SpatialUiKit.Subtitle;

            _status = SpatialUiKit.SnackToast(_llmGroup.transform, "Status", "",
                new Vector2(0f, -264f), new Vector2(664f, 44f));

            _llmAdvanced = BuildAdvancedCard(_llmGroup.transform, "LlmAdvanced", () => ToggleLlmAdvanced(false));
            _endpoint = SpatialUiKit.InputCard(_llmAdvanced.transform, "LlmEndpoint", "服务地址", "https://...",
                new Vector2(0f, 82f), new Vector2(616f, SpatialUiKit.MinTouchHeight), 512);
            _model = SpatialUiKit.InputCard(_llmAdvanced.transform, "LlmModel", "模型名称", "deepseek-chat",
                new Vector2(0f, 16f), new Vector2(616f, SpatialUiKit.MinTouchHeight), 256);
            SpatialUiKit.Toggle(_llmAdvanced.transform, "JsonModeToggle", "结构化 JSON", _jsonMode,
                new Vector2(-130f, -52f), new Vector2(290f, SpatialUiKit.MinTouchHeight), v => _jsonMode = v);
            _llmAdvanced.SetActive(false);
        }

        private static GameObject CreateGroup(Transform root, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = LayerMask.NameToLayer("UI");
            go.transform.SetParent(root, false);
            ((RectTransform)go.transform).sizeDelta = new Vector2(720f, 640f);
            return go;
        }

        private static void CreateAction(Transform root, string name, string caption, float x, float y,
            float width, SpatialUiKit.Emphasis emphasis, UnityEngine.Events.UnityAction click)
        {
            var btn = SpatialUiKit.Button(root, name, caption, new Vector2(x, y),
                new Vector2(width, SpatialUiKit.MinTouchHeight), emphasis, click);
            var txt = btn.GetComponentInChildren<TMP_Text>();
            if (txt != null) txt.fontSize = SpatialUiKit.Body;
        }

        private void SetServiceTab(int index)
        {
            _serviceTab = index;
            if (_llmAdvanced != null) _llmAdvanced.SetActive(false);
            if (_tripoAdvanced != null) _tripoAdvanced.SetActive(false);
            _llmGroup.SetActive(index == 0);
            _tripoGroup.SetActive(index == 1);
            _comfortGroup.SetActive(index == 2);
            SpatialUiKit.SetChipSelected(_comfortTab, index == 2);
            UpdateTabButtons();
        }

        private void SelectProvider(int index)
        {
            if (_busy) return;
            _providerIndex = index;
            _endpoint.text = ProviderEndpoints[index];
            _model.text = ProviderModels[index];
            _key.text = "";
            _clearLlmKey = false;
            _keyHint.text = "当前密钥：" + LocalAiConfig.Mask(DeepSeekConfig.Load().ApiKey) + "（留空不修改）";
            _status.text = index == 2 ? "请填写自定义服务地址与模型名称" : "已填入预设，可修改后保存";
            UpdateProviderButtons();
        }

        private void LoadDrafts()
        {
            var llm = DeepSeekConfig.Load();
            _providerIndex = llm.ProviderId == "openai" ? 1 : llm.ProviderId == "deepseek" ? 0 : 2;
            _endpoint.text = llm.Endpoint;
            _model.text = llm.Model;
            _key.text = "";
            _clearLlmKey = false;
            _jsonMode = llm.UseJsonMode;
            _keyHint.text = "当前密钥：" + LocalAiConfig.Mask(llm.ApiKey) + "（留空不修改）";
            var tripo = LocalAiConfig.LoadTripo();
            _tripoEndpoint.text = tripo.Endpoint;
            _tripoBalance.text = tripo.BalanceEndpoint;
            _tripoKey.text = "";
            _clearTripoKey = false;
            _tripoKeyHint.text = "当前密钥：" + LocalAiConfig.Mask(tripo.ApiKey) + "（留空不修改）";
            _status.text = "选择服务商或直接编辑服务参数";
            UpdateProviderButtons();
            SetServiceTab(_serviceTab);
        }
    }
}
