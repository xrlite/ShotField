using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ShotField.RuntimeUI
{
    internal sealed class DirectorNavigationRail : MonoBehaviour
    {
        private const float Wide = 176f;
        private const float Narrow = 72f;
        private const float Height = 424f;
        private const float Distance = 1.35f;
        private const float EyeFloorHeight = 1.35f;
        private const float Yaw = -38f;
        private static readonly string[] Labels = { "故事", "摆场", "实拍", "剪辑", "出片", "设置" };

        private readonly RectTransform[] _buttons = new RectTransform[Labels.Length];
        private readonly RectTransform[] _icons = new RectTransform[Labels.Length];
        private readonly TMP_Text[] _labels = new TMP_Text[Labels.Length];
        private RectTransform _canvas;
        private RectTransform _panel;
        private RectTransform _selectedStripe;
        private XrAiConnectionView _drawer;
        private bool? _compact;

        public static DirectorNavigationRail Create(Transform parent, Camera camera, XrAiConnectionView drawer)
        {
            var canvas = ShotFieldUI.CreateWorldCanvas(parent, camera, new Vector2(Wide, Height));
            canvas.name = "DirectorNavigationCanvas";
            var rail = canvas.gameObject.AddComponent<DirectorNavigationRail>();
            rail._canvas = canvas;
            rail._drawer = drawer;
            rail.Build();
            return rail;
        }

        public void Refresh(Transform eyes, TabletopDirector table, bool visible)
        {
            if (gameObject.activeSelf != visible) gameObject.SetActive(visible);
            if (!visible || eyes == null) return;
            bool compact = table != null && table.currentMode == TabletopDirector.ScaleMode.Immersive1to1;
            if (_compact != compact) Reflow(compact);

            var facing = Quaternion.AngleAxis(Yaw, Vector3.up) * SpatialUiZonePose.HorizontalForward(eyes);
            float rise = Mathf.Clamp(EyeFloorHeight - eyes.position.y, -1.30f, 1.30f);
            var offset = facing * Mathf.Sqrt(Distance * Distance - rise * rise) + Vector3.up * rise;
            SpatialUiZonePose.Place(_canvas, eyes, eyes.position + offset, table);

            int selected = _drawer.SelectedDirectorPage;
            if (_selectedStripe.gameObject.activeSelf != (selected >= 0))
                _selectedStripe.gameObject.SetActive(selected >= 0);
            if (selected >= 0)
                _selectedStripe.anchoredPosition = new Vector2(-_panel.rect.width * 0.5f + 7f, RowY(selected));
        }

        private void Build()
        {
            _panel = ShotFieldUI.CreatePanel(_canvas, _canvas.sizeDelta);
            _panel.name = "DirectorNavigationRail";
            for (int i = 0; i < Labels.Length; i++)
            {
                int index = i;
                var button = ShotFieldUI.CreateButton(_panel, ShotFieldUI.ButtonKind.Secondary, Labels[i],
                    new Vector2(0f, RowY(i)), Wide - 16f, () => _drawer.PressNavigation(index));
                button.name = i == 5 ? "AiSettingsBtn" : "Tab_" + i;
                _buttons[i] = (RectTransform)button.transform;
                _labels[i] = button.GetComponentInChildren<TMP_Text>();
                _icons[i] = DirectorNavigationIcons.Attach(button.transform, i);
            }
            var stripe = RuntimeUiFactory.CreatePanel(_panel, "ActiveStripe", ShotFieldUI.Champagne,
                Vector2.zero, new Vector2(4f, 29f));
            stripe.GetComponent<Image>().raycastTarget = false;
            _selectedStripe = (RectTransform)stripe.transform;
            Reflow(false);
        }

        private void Reflow(bool compact)
        {
            _compact = compact;
            float width = compact ? Narrow : Wide;
            _panel.sizeDelta = _canvas.sizeDelta = new Vector2(width, Height);
            for (int i = 0; i < _buttons.Length; i++)
            {
                _buttons[i].sizeDelta = new Vector2(width - 16f, ShotFieldUI.SecondaryHeightPixels);
                _icons[i].anchoredPosition = new Vector2(compact ? 0f : -43f, 0f);
                var label = _labels[i];
                label.rectTransform.anchoredPosition = new Vector2(20f, 0f);
                label.rectTransform.sizeDelta = new Vector2(72f, ShotFieldUI.SecondaryHeightPixels);
                label.gameObject.SetActive(!compact);
            }
        }

        private static float RowY(int index) => 164f - index * 64f - (index == 5 ? 8f : 0f);
    }
}
