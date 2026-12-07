using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace ShotField.RuntimeUI
{
    /// <summary>镜场空间 UI 复合控件：分区标题、选择芯片、开关、圆角输入卡与提示条。</summary>
    public static partial class SpatialUiKit
    {
        public static TMP_Text SectionHeader(Transform parent, string name, string text, Vector2 pos,
            float width, bool divider = false)
        {
            var label = RuntimeUiFactory.CreateTmpLabel(parent, name, text, (int)Section, pos,
                new Vector2(width, 32f), TextPrimary);
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.fontStyle = FontStyles.Bold;
            if (divider) Divider(parent, pos.y - 20f, width);
            return label;
        }

        public static Button Chip(Transform parent, string name, string label, bool selected, Vector2 pos,
            Vector2 size, UnityAction onClick = null)
        {
            var btn = Button(parent, name, label, pos, size, Emphasis.Secondary, onClick);
            var txt = btn.GetComponentInChildren<TMP_Text>();
            if (txt != null) txt.fontSize = Subtitle;
            SetChipSelected(btn, selected);
            return btn;
        }

        public static void SetChipSelected(Button btn, bool selected)
        {
            if (btn == null) return;
            var img = btn.GetComponent<Image>();
            if (img != null) SetSurfaceColor(img, selected ? SelectedFill : Control,
                selected ? TokenRole.SelectedFill : TokenRole.Control);
            var txt = btn.GetComponentInChildren<TMP_Text>();
            if (txt != null) txt.color = selected ? SelectedAccent : TextPrimary;
        }

        public static Button Toggle(Transform parent, string name, string label, bool initialValue,
            Vector2 pos, Vector2 size, System.Action<bool> onChanged = null)
        {
            bool state = initialValue;
            var btn = Button(parent, name, FormatToggle(label, state), pos, size, Emphasis.Secondary);
            var txt = btn.GetComponentInChildren<TMP_Text>();
            if (txt != null) txt.fontSize = Subtitle;
            SetChipSelected(btn, state);
            btn.onClick.AddListener(() =>
            {
                state = !state;
                if (txt != null) txt.text = FormatToggle(label, state);
                SetChipSelected(btn, state);
                onChanged?.Invoke(state);
            });
            return btn;
        }

        private static string FormatToggle(string label, bool on) =>
            on ? $"{label} · 开" : $"{label} · 关";

        public static TMP_InputField InputCard(Transform parent, string name, string caption, string placeholder,
            Vector2 pos, Vector2 size, int characterLimit = 512, bool secret = false, float labelWidth = 128f)
        {
            var card = Surface(parent, name + "Card", pos, size, CornerControl, Card, border: true, shadow: false);
            card.GetComponent<Image>().raycastTarget = false;
            float pad = 16f;
            var cap = RuntimeUiFactory.CreateTmpLabel(card.transform, name + "Label", caption, (int)Caption,
                new Vector2(-size.x * 0.5f + pad + labelWidth * 0.5f, 0f),
                new Vector2(labelWidth, size.y - 8f), TextSecondary);
            cap.alignment = TextAlignmentOptions.MidlineLeft;

            float fieldWidth = Mathf.Max(120f, size.x - labelWidth - pad * 2.5f);
            float fieldX = size.x * 0.5f - pad - fieldWidth * 0.5f;
            var field = RuntimeUiFactory.CreateTmpInputField(card.transform, name, string.Empty,
                new Vector2(fieldWidth, size.y - 8f), characterLimit);
            ((RectTransform)field.transform).anchoredPosition = new Vector2(fieldX, 0f);
            field.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0f);
            field.textComponent.fontSize = Caption;
            field.textComponent.color = TextPrimary;
            if (secret) field.contentType = TMP_InputField.ContentType.Password;
            if (!string.IsNullOrEmpty(placeholder))
            {
                var ph = RuntimeUiFactory.CreateTmpLabel(field.transform, "Placeholder", placeholder,
                    (int)Caption, Vector2.zero, new Vector2(fieldWidth - 16f, size.y - 12f), MistSilver);
                ph.alignment = TextAlignmentOptions.MidlineLeft;
                field.placeholder = ph;
            }
            return field;
        }

        public static TMP_Text SnackToast(Transform parent, string name, string text, Vector2 pos, Vector2 size,
            Color? accent = null)
        {
            var toast = Surface(parent, name, pos, size, CornerControl, Card, border: true, shadow: false);
            toast.GetComponent<Image>().raycastTarget = false;
            var label = RuntimeUiFactory.CreateTmpLabel(toast.transform, "ToastText", text, (int)Caption,
                Vector2.zero, size - new Vector2(28f, 8f), accent ?? TextSecondary);
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.overflowMode = TextOverflowModes.Ellipsis;
            return label;
        }
    }
}
