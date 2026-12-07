using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ShotField.RuntimeUI
{
    /// <summary>Stage picker inside the existing asset drawer. Choosing a card only previews the change.</summary>
    public sealed class StageDrawerSection : MonoBehaviour
    {
        private const string Outdoor = "DirectorCases/OutdoorOpen";
        private const string Studio = "DirectorCases/StudioBlank";
        private const string Store = "DirectorCases/ConvenienceStore";

        private GameObject _cards;
        private GameObject _confirm;
        private TMP_Text _current;
        private TMP_Text _question;
        private Button _restore;
        private string _pending;

        internal void Build(float width)
        {
            _cards = new GameObject("StageCards", typeof(RectTransform));
            _cards.transform.SetParent(transform, false);
            _confirm = new GameObject("ConfirmStageChange", typeof(RectTransform));
            _confirm.transform.SetParent(transform, false);
            var cards = _cards.transform;
            _current = StageLabel(cards, "CurrentStage", "", 0, 94, width - 28, 32, SpatialUiKit.TextPrimary, (int)SpatialUiKit.Caption);
            float cardWidth = (width - 48f) / 3f;
            Card(cards, "IndoorLiving", "室内客厅", "亲近的室内对白", string.Empty, -cardWidth - 8f, cardWidth);
            Card(cards, "OutdoorOpen", "室外空地", "16 × 14 m · 白模", Outdoor, 0, cardWidth);
            Card(cards, "StudioBlank", "空白摄影棚", "12 × 10 m · 白模", Studio, cardWidth + 8f, cardWidth);
            _restore = SpatialUiKit.Button(cards, "RestorePreviousStage", "恢复上一舞台",
                new Vector2(0, -78), new Vector2(240, SpatialUiKit.MinTouchHeight), SpatialUiKit.Emphasis.Ghost,
                () => Ask(WelcomeHubProjectState.PreviousStageResource));
            _question = StageLabel(_confirm.transform, "StageChangeQuestion", "", 0, 42, width - 28, 72,
                SpatialUiKit.TextPrimary, (int)SpatialUiKit.Subtitle);
            SpatialUiKit.Button(_confirm.transform, "CancelStageChange", "取消",
                new Vector2(-128, -48), new Vector2(204, SpatialUiKit.MinTouchHeight),
                SpatialUiKit.Emphasis.Secondary, ResetSelection);
            SpatialUiKit.Button(_confirm.transform, "ApplyStageChange", "切换舞台",
                new Vector2(128, -48), new Vector2(204, SpatialUiKit.MinTouchHeight),
                SpatialUiKit.Emphasis.Primary, ApplySelection);
            ResetSelection();
        }

        private void Card(Transform parent, string id, string title, string detail, string resource, float x, float width)
        {
            var card = SpatialUiKit.Surface(parent, "StageCard_" + id, new Vector2(x, 12),
                new Vector2(width, 102f), SpatialUiKit.CornerControl, SpatialUiKit.Control, border: true, shadow: false);
            var button = card.AddComponent<Button>();
            button.targetGraphic = card.GetComponent<Image>();
            button.onClick.AddListener(() => Ask(resource));
            StageLabel(card.transform, "StageTitle", title, 0, 16, width - 16, 36, SpatialUiKit.TextPrimary, (int)SpatialUiKit.Subtitle);
            StageLabel(card.transform, "StageUse", detail, 0, -20, width - 16, 30, SpatialUiKit.TextSecondary, (int)SpatialUiKit.Caption);
        }

        private static TMP_Text StageLabel(Transform parent, string id, string text, float x, float y, float width,
            float height, Color color, int size = 19)
        {
            var label = RuntimeUiFactory.CreateTmpLabel(parent, id, text, size,
                new Vector2(x, y), new Vector2(width, height), color);
            label.raycastTarget = false;
            return label;
        }

        private void OnEnable() => ResetSelection();
        private void OnDisable() => ResetSelection();

        private void ResetSelection()
        {
            _pending = null;
            if (_cards == null || _confirm == null) return;
            _confirm.SetActive(false);
            _cards.SetActive(true);
            _current.text = "当前舞台 · " + Title(WelcomeHubProjectState.CaseResource);
            _restore.gameObject.SetActive(WelcomeHubProjectState.PreviousStageResource != null &&
                WelcomeHubProjectState.PreviousStageResource != WelcomeHubProjectState.CaseResource);
        }

        private void Ask(string resource)
        {
            if (resource == null) return;
            if (resource == WelcomeHubProjectState.CaseResource)
            {
                _current.color = SpatialUiKit.Gold;
                _current.text = "当前舞台 · " + Title(resource);
                return;
            }
            _current.color = SpatialUiKit.TextPrimary;
            _pending = resource;
            _question.text = $"切换至「{Title(resource)}」？\n当前舞台的布置会保留，可以返回继续。";
            _cards.SetActive(false);
            _confirm.SetActive(true);
        }

        private void ApplySelection()
        {
            if (_pending == null) return;
            if (FindAnyObjectByType<ActorPossessionController>()?.IsRecording == true)
            {
                _question.text = "请先结束演员录制，再切换舞台。";
                return;
            }
            if (!WelcomeHubProjectState.ChangeStage(_pending))
            {
                _question.text = "这个舞台暂时无法打开。当前舞台已保留。";
                return;
            }
            var presetId = _pending switch
            {
                Outdoor => Core.StagePresetId.OutdoorOpen,
                Studio => Core.StagePresetId.StudioBlank,
                _ => Core.StagePresetId.IndoorLiving
            };
            Core.StagePresetCatalog.SetActive(presetId);
            ResetSelection();
            var workspace = FindAnyObjectByType<ThreeCardWorkspace>();
            if (workspace != null && workspace.IsOpen(ThreeCardWorkspace.DrawerId))
                workspace.ToggleCard(ThreeCardWorkspace.DrawerId);
        }

        private static string Title(string resource) => resource switch
        {
            Outdoor => "室外空地", Studio => "空白摄影棚", Store => "便利店", _ => "室内客厅"
        };
    }
}
