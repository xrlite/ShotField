using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using TMPro;

namespace ShotField.RuntimeUI
{
    public static class RuntimeUiFactory
    {
        private static TMP_FontAsset _cachedFont;
        private static TMP_FontAsset _fallbackFont;

        private static TMP_FontAsset GetUiFont()
        {
            if (_cachedFont == null) _cachedFont = Resources.Load<TMP_FontAsset>("Fonts/ShotFieldSansSC SDF");
            if (_cachedFont != null &&
                (_fallbackFont == null || _cachedFont.fallbackFontAssetTable?.Contains(_fallbackFont) != true))
                EnsureFallbackFont(_cachedFont);
            return _cachedFont;
        }

        private static void EnsureFallbackFont(TMP_FontAsset primary)
        {
            if (primary == null) return;
            if (primary.fallbackFontAssetTable == null)
                primary.fallbackFontAssetTable = new System.Collections.Generic.List<TMP_FontAsset>();
            // 运行时 CreateFontAsset 产物不持久化，保存后只剩 null 空槽；空槽会占位但补不了字，先清掉再补。
            primary.fallbackFontAssetTable.RemoveAll(f => f == null);
            var symbols = Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");
            if (symbols != null && symbols != primary && !primary.fallbackFontAssetTable.Contains(symbols))
                primary.fallbackFontAssetTable.Add(symbols);
            if (_fallbackFont == null) _fallbackFont = BuildFallbackFont();
            if (_fallbackFont == null) return;
            if (!primary.fallbackFontAssetTable.Contains(_fallbackFont))
                primary.fallbackFontAssetTable.Add(_fallbackFont);
        }

        private static TMP_FontAsset BuildFallbackFont()
        {
            // 只用工程自带的 Assets/Fonts/ShotFieldSansSC-Regular.otf 建回退，
            // 禁止引用任何操作系统字体名（Windows 字体在 Android 上不存在，是 dev.18 缺字根因）。
            // 主图集覆盖内置界面。独立回退图集处理用户剧本中的生僻字。
            var primary = _cachedFont;
            if (primary == null || primary.sourceFontFile == null) return null;
            var fa = TMP_FontAsset.CreateFontAsset(primary.sourceFontFile, 72, 6,
                UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 1024, 1024,
                AtlasPopulationMode.Dynamic, true);
            if (fa == null) return null;
            fa.name = "ShotFieldFallback_Bundled";
            fa.isMultiAtlasTexturesEnabled = true;
            return fa;
        }

        private static void ApplyUiText(TMP_Text txt, TMP_FontAsset font)
        {
            if (font == null || txt == null) return;
            txt.font = font;
        }

        public static GameObject CreatePanel(Transform parent, string name, Color bg, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.layer = LayerMask.NameToLayer("UI");
            go.transform.SetParent(parent, false);
            var canvas = go.GetComponentInParent<Canvas>(true);
            if (canvas != null && canvas.renderMode == RenderMode.WorldSpace)
                canvas.gameObject.layer = go.layer;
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
            go.layer = LayerMask.NameToLayer("UI");
            go.transform.SetParent(parent, false);
            var txt = go.GetComponent<Text>();
            txt.text = text;
            txt.fontSize = Mathf.Max(fontSize, MinReadableFontSize);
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
            go.layer = LayerMask.NameToLayer("UI");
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
            // 2026-12-04：textViewport 上没有任何 mask，TMP 的 Masking 溢出模式等于不裁切，
            // 长剧本会把白字铺满整个场景（Editor 实测 9090 字糊屏）。补 RectMask2D 才真正裁在框内。
            if (go.GetComponent<RectMask2D>() == null) go.AddComponent<RectMask2D>();
            var field = go.AddComponent<TMP_InputField>();
            var textGo = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            textGo.layer = LayerMask.NameToLayer("UI");
            textGo.transform.SetParent(go.transform, false);
            var text = textGo.GetComponent<TextMeshProUGUI>();
            ApplyUiText(text, GetUiFont());
            text.fontSize = MinReadableFontSize; text.raycastTarget = false; text.alignment = TextAlignmentOptions.Left;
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
