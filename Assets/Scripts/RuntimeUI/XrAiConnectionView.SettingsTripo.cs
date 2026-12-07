using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ShotField.RuntimeUI
{
    public sealed partial class XrAiConnectionView
    {
        private void BuildTripoGroup(Transform root)
        {
            _tripoGroup = CreateGroup(root, "TripoGroup");
            SpatialUiKit.SectionHeader(_tripoGroup.transform, "TripoTitle", "3D 资产服务",
                new Vector2(0f, 146f), 664f);
            _tripoKey = SpatialUiKit.InputCard(_tripoGroup.transform, "TripoKey", "服务密钥",
                "留空不修改", new Vector2(-68f, 82f), new Vector2(528f, SpatialUiKit.MinTouchHeight),
                256, secret: true);

            var clearTripo = SpatialUiKit.Button(_tripoGroup.transform, "ClearTripoKey", "清除密钥",
                new Vector2(268f, 82f), new Vector2(128f, SpatialUiKit.MinTouchHeight), SpatialUiKit.Emphasis.Ghost,
                () => { _clearTripoKey = true; _tripoKey.text = ""; _tripoKeyHint.text = "保存后将清除当前密钥"; });
            var clearTxt = clearTripo.GetComponentInChildren<TMP_Text>();
            if (clearTxt != null) clearTxt.fontSize = SpatialUiKit.Caption;

            _tripoKeyHint = RuntimeUiFactory.CreateTmpLabel(_tripoGroup.transform, "TripoKeyHint", "",
                (int)SpatialUiKit.Caption, new Vector2(0f, 36f), new Vector2(664f, 26f),
                SpatialUiKit.TextSecondary);
            _tripoKeyHint.alignment = TextAlignmentOptions.MidlineLeft;

            CreateAction(_tripoGroup.transform, "SaveTripo", "保存设置", -116f, -14f, 216f,
                SpatialUiKit.Emphasis.Primary, SaveSettings);
            CreateAction(_tripoGroup.transform, "TestTripo", "测试连接", 116f, -14f, 216f,
                SpatialUiKit.Emphasis.Secondary, () => Run(false));

            var note = RuntimeUiFactory.CreateTmpLabel(_tripoGroup.transform, "TripoNote",
                "支持主流 3D 生成服务，也能接你自己的。", (int)SpatialUiKit.Caption,
                new Vector2(0f, -86f), new Vector2(664f, 34f), SpatialUiKit.TextSecondary);
            note.alignment = TextAlignmentOptions.MidlineLeft;

            var advBtn = SpatialUiKit.Button(_tripoGroup.transform, "TripoAdvancedBtn", "高级设置 · 接口地址",
                new Vector2(0f, -156f), new Vector2(360f, SpatialUiKit.MinTouchHeight),
                SpatialUiKit.Emphasis.Ghost, () => ToggleTripoAdvanced(true));
            var advTxt = advBtn.GetComponentInChildren<TMP_Text>();
            if (advTxt != null) advTxt.fontSize = SpatialUiKit.Subtitle;

            _tripoStatus = SpatialUiKit.SnackToast(_tripoGroup.transform, "TripoStatus", "",
                new Vector2(0f, -264f), new Vector2(664f, 44f));

            _tripoAdvanced = BuildAdvancedCard(_tripoGroup.transform, "TripoAdvanced", () => ToggleTripoAdvanced(false));
            _tripoEndpoint = SpatialUiKit.InputCard(_tripoAdvanced.transform, "TripoEndpoint", "生成地址",
                "https://...", new Vector2(0f, 64f), new Vector2(616f, SpatialUiKit.MinTouchHeight), 512);
            _tripoBalance = SpatialUiKit.InputCard(_tripoAdvanced.transform, "TripoBalance", "余额地址",
                "https://...", new Vector2(0f, -2f), new Vector2(616f, SpatialUiKit.MinTouchHeight), 512);
            _tripoAdvanced.SetActive(false);
        }

        private static GameObject BuildAdvancedCard(Transform parent, string name, UnityEngine.Events.UnityAction onDone)
        {
            var card = SpatialUiKit.Surface(parent, name, new Vector2(0f, -20f), new Vector2(664f, 310f),
                SpatialUiKit.CornerCard, SpatialUiKit.Card, border: true, shadow: true,
                useGlass: true, role: SpatialUiKit.TokenRole.Card);
            card.GetComponent<Image>().raycastTarget = true;
            SpatialUiKit.SectionHeader(card.transform, "AdvTitle", "高级设置", new Vector2(0f, 128f), 616f);
            SpatialUiKit.Button(card.transform, "AdvDone", "收起高级设置", new Vector2(180f, -112f),
                new Vector2(216f, SpatialUiKit.MinTouchHeight), SpatialUiKit.Emphasis.Secondary, onDone);
            return card;
        }

        private void ToggleLlmAdvanced(bool open) { if (_llmAdvanced != null) _llmAdvanced.SetActive(open); }
        private void ToggleTripoAdvanced(bool open) { if (_tripoAdvanced != null) _tripoAdvanced.SetActive(open); }

        private void UpdateProviderButtons()
        {
            for (int i = 0; i < _providerButtons.Length; i++)
            {
                if (_providerButtons[i] == null) continue;
                var txt = _providerButtons[i].GetComponentInChildren<TMP_Text>();
                if (txt != null) txt.text = (i == _providerIndex ? "● " : "") + ProviderNames[i];
                SpatialUiKit.SetChipSelected(_providerButtons[i], i == _providerIndex);
            }
        }

        private void UpdateTabButtons()
        {
            SpatialUiKit.SetChipSelected(_llmTab, _serviceTab == 0);
            SpatialUiKit.SetChipSelected(_tripoTab, _serviceTab == 1);
        }
    }
}
