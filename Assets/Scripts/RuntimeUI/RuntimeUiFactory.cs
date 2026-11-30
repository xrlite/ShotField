using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using TMPro;

namespace ShotField.RuntimeUI
{
    public static class RuntimeUiFactory
    {
        private static TMP_FontAsset _cachedFont;
        private static Material _cachedTextMaterial;

        private static TMP_FontAsset GetUiFont()
        {
            if (_cachedFont == null)
            {
                _cachedFont = Resources.Load<TMP_FontAsset>("Fonts/ShotFieldSansSC SDF");
                if (_cachedFont != null) _cachedFont.isMultiAtlasTexturesEnabled = true;
            }
            return _cachedFont;
        }

        private static Material GetUiTextMaterial(TMP_FontAsset font)
        {
            if (_cachedTextMaterial == null)
            {
                var shader = Shader.Find("ShotField/UIAtlasText");
                if (shader != null) _cachedTextMaterial = new Material(shader) { name = "ShotFieldUIAtlasText" };
                else if (font != null) _cachedTextMaterial = font.material; // build stripping fallback; never pass null to TMP
            }
            if (_cachedTextMaterial != null && font != null)
                _cachedTextMaterial.SetTexture("_MainTex", font.atlasTexture);
            return _cachedTextMaterial;
        }

        private static void ApplyUiText(TMP_Text txt, TMP_FontAsset font)
        {
            if (font == null) return;
            txt.font = font;
            var material = GetUiTextMaterial(font);
            if (material != null) txt.fontMaterial = material;
        }

        public static GameObject CreatePanel(Transform parent, string name, Color bg, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.color = bg;
            var rt = (RectTransform)go.transform;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return go;
        }

        public static Button CreateButton(Transform parent, string name, string label, Vector2 pos, Vector2? size = null, Color? bg = null, UnityAction onClick = null)
        {
            var btnSize = size ?? new Vector2(100f, 45f);
            var go = CreatePanel(parent, name, bg ?? new Color(0.24f, 0.26f, 0.30f, 0.95f), pos, btnSize);
            var btn = go.AddComponent<Button>();
            var lbl = CreateLabel(go.transform, "Label", label, 12, Vector2.zero, btnSize, Color.white);
            lbl.raycastTarget = false;
            if (onClick != null) btn.onClick.AddListener(onClick);
            return btn;
        }

        public static Text CreateLabel(Transform parent, string name, string text, int fontSize, Vector2 pos, Vector2? size = null, Color? color = null, Font font = null, FontStyle style = FontStyle.Normal)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var txt = go.GetComponent<Text>();
            txt.text = text;
            txt.fontSize = fontSize;
            txt.fontStyle = style;
            txt.color = color ?? Color.white;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.raycastTarget = false;
            txt.font = font ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var rt = (RectTransform)go.transform;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size ?? new Vector2(280f, 30f);
            return txt;
        }

        public static void SetStatus(Text target, string message)
        {
            if (target != null) target.text = message;
        }

        /// <summary>TMP 标签：保留位置/尺寸/颜色/对齐/字号语义；显式挂中文 SDF，不依赖默认回退。</summary>
        /// <summary>可读字号下限（待裁定 §4.3：最小 ≥16px，关键标题 ≥20px）。所有 TMP 文本都经这里，故在此统一收口。</summary>
        public const int MinReadableFontSize = 16;

        public static TextMeshProUGUI CreateTmpLabel(Transform parent, string name, string text, int fontSize,
            Vector2 pos, Vector2? size = null, Color? color = null, FontStyle style = FontStyle.Normal)
        {
            // 统一收口：调用方传 12/13/14 一律抬到 16，避免新代码再写小字号。
            // 注意：抬高字号后原有的固定高度框可能裁切，需要时改 rect 高度，不要回退字号。
            if (fontSize < MinReadableFontSize) fontSize = MinReadableFontSize;
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var txt = go.GetComponent<TextMeshProUGUI>();
            ApplyUiText(txt, GetUiFont());
            txt.text = text;
            txt.fontSize = fontSize;
            txt.fontStyle = style == FontStyle.Bold ? FontStyles.Bold : FontStyles.Normal;
            txt.color = color ?? Color.white;
            txt.alignment = TextAlignmentOptions.Center;
            txt.raycastTarget = false;
            txt.textWrappingMode = TextWrappingModes.Normal;
            txt.overflowMode = TextOverflowModes.Truncate;
            var rt = (RectTransform)go.transform;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size ?? new Vector2(280f, 30f);
            return txt;
        }

        public static Button CreateTmpButton(Transform parent, string name, string label, Vector2 pos,
            Vector2? size = null, Color? bg = null, UnityAction onClick = null)
        {
            var btnSize = size ?? new Vector2(100f, 45f);
            var go = CreatePanel(parent, name, bg ?? new Color(0.24f, 0.26f, 0.30f, 0.95f), pos, btnSize);
            var btn = go.AddComponent<Button>();
            var lbl = CreateTmpLabel(go.transform, "Label", label, 12, Vector2.zero, btnSize, Color.white);
            lbl.raycastTarget = false;
            if (onClick != null) btn.onClick.AddListener(onClick);
            return btn;
        }

        public static TMP_InputField CreateTmpInputField(Transform parent, string name, string value, Vector2 size,
            int characterLimit = 64)
        {
            var go = CreatePanel(parent, name, new Color(0.08f, 0.09f, 0.11f, 0.98f), Vector2.zero, size);
            var field = go.AddComponent<TMP_InputField>();
            var textGo = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            textGo.transform.SetParent(go.transform, false);
            var text = textGo.GetComponent<TextMeshProUGUI>();
            ApplyUiText(text, GetUiFont());
            text.fontSize = 13; text.raycastTarget = false; text.alignment = TextAlignmentOptions.Left;
            var rt = (RectTransform)textGo.transform;
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(10f, 5f); rt.offsetMax = new Vector2(-10f, -5f);
            field.textViewport = (RectTransform)go.transform;
            field.textComponent = text;
            field.lineType = TMP_InputField.LineType.SingleLine;
            field.characterLimit = characterLimit; field.text = value;
            return field;
        }

        public static void SetStatusTmp(TMP_Text target, string message)
        {
            if (target != null) target.text = message;
        }
    }
}
