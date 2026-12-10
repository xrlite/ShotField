using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 镜场空间 UI 核心组件：圆角精灵、9-slice 表面、描边投影、统一按钮与分割线。
    /// 令牌定义见 <c>SpatialUiKit.Tokens.cs</c>，复合控件见 <c>SpatialUiKit.Controls.cs</c>。
    /// </summary>
    public static partial class SpatialUiKit
    {
        private static readonly Dictionary<int, Sprite> _rounded = new Dictionary<int, Sprite>();
        private static readonly Dictionary<int, Sprite> _rings = new Dictionary<int, Sprite>();

        public enum Emphasis { Primary, Secondary, Ghost }

        /// <summary>圆角环（只有边缘 1.5px 不透明）。Ghost 按钮与描边均使用它，防止半透明实底叠加透色。</summary>
        public static Sprite RoundedRing(int radius)
        {
            radius = Mathf.Clamp(radius, 2, 64);
            if (_rings.TryGetValue(radius, out var cached) && cached != null) return cached;
            int size = radius * 2 + 4;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Ring" + radius };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = Mathf.Max(radius + 1 - x, x - (size - radius - 2), 0);
                float dy = Mathf.Max(radius + 1 - y, y - (size - radius - 2), 0);
                float dist = Mathf.Sqrt(dx * dx + dy * dy);
                float outer = Mathf.Clamp01(radius + 0.5f - dist);
                float inner = Mathf.Clamp01(radius - 1.5f - dist);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(outer - inner) * 255f));
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            tex.filterMode = FilterMode.Bilinear;
            var sprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(radius, radius, radius, radius));
            sprite.name = "Ring" + radius;
            _rings[radius] = sprite;
            return sprite;
        }

        /// <summary>运行时生成 9-slice 圆角矩形精灵（抗锯齿）。同一半径只生成一次。</summary>
        public static Sprite Rounded(int radius)
        {
            radius = Mathf.Clamp(radius, 2, 64);
            if (_rounded.TryGetValue(radius, out var cached) && cached != null) return cached;
            int size = radius * 2 + 4;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Rounded" + radius };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = Mathf.Max(radius + 1 - x, x - (size - radius - 2), 0);
                float dy = Mathf.Max(radius + 1 - y, y - (size - radius - 2), 0);
                float dist = Mathf.Sqrt(dx * dx + dy * dy);
                float alpha = Mathf.Clamp01(radius + 0.5f - dist);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            tex.filterMode = FilterMode.Bilinear;
            var sprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(radius, radius, radius, radius));
            sprite.name = "Rounded" + radius;
            _rounded[radius] = sprite;
            return sprite;
        }

        /// <summary>圆角表面：可带 1px 高光描边与柔和投影。useGlass=true 走自适应云晶玻璃材质（Simple UV）。</summary>
        public static GameObject Surface(Transform parent, string name, Vector2 pos, Vector2 size,
            int radius, Color color, bool border = true, bool shadow = true,
            bool useGlass = false, TokenRole role = TokenRole.Custom)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.layer = LayerMask.NameToLayer("UI");
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var img = go.GetComponent<Image>();
            if (useGlass)
            {
                ApplyGlassSurface(img, color, radius, role);
                if (shadow) AddLayer(go.transform, "Shadow", new Vector2(0f, -6f), size + new Vector2(20f, 20f),
                    radius + 8, Shadow, 0, false);
                return go;
            }
            img.sprite = Rounded(radius);
            img.type = Image.Type.Sliced;
            img.color = color;
            if (shadow) AddLayer(go.transform, "Shadow", new Vector2(0f, -6f), size + new Vector2(20f, 20f),
                radius + 8, Shadow, 0, false);
            if (border) AddLayer(go.transform, "Hairline", Vector2.zero, size + new Vector2(2f, 2f),
                radius + 1, Hairline, 1, true);
            return go;
        }

        public static void ApplyGlassSurface(Image img, Color color, int radius, TokenRole role = TokenRole.Custom)
        {
            if (img == null) return;
            img.sprite = null;
            img.type = Image.Type.Simple;
            SpatialGlass.Apply(img, color, radius);
            var binder = img.GetComponent<SpatialGlassBinder>();
            if (binder != null)
                binder.SetRole(role != TokenRole.Custom ? role : ResolveRole(color));
        }

        public static void SetSurfaceColor(Image img, Color color, TokenRole? roleOverride = null)
        {
            if (img == null) return;
            var binder = img.GetComponent<SpatialGlassBinder>();
            if (binder != null)
            {
                binder.SetBaseColor(color);
                if (roleOverride.HasValue) binder.SetRole(roleOverride.Value);
                else
                {
                    var inferred = ResolveRole(color);
                    if (inferred != TokenRole.Custom) binder.SetRole(inferred);
                }
                return;
            }
            img.color = color;
        }

        public static Color GetSurfaceColor(Image img)
        {
            if (img == null) return Color.clear;
            var binder = img.GetComponent<SpatialGlassBinder>();
            return binder != null ? binder.BaseColor : img.color;
        }

        private static void AddLayer(Transform parent, string name, Vector2 offset, Vector2 size,
            int radius, Color color, int index, bool ring)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.layer = LayerMask.NameToLayer("UI");
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchoredPosition = offset;
            rt.sizeDelta = size;
            rt.SetSiblingIndex(index);
            var img = go.GetComponent<Image>();
            img.sprite = ring ? RoundedRing(radius) : Rounded(radius);
            img.type = Image.Type.Sliced;
            img.color = color;
            img.raycastTarget = false;
        }

        /// <summary>统一按钮：胶囊形 + 描边 + 按压反馈。Primary 用香槟金实底，全页只应有一个。</summary>
        public static Button Button(Transform parent, string name, string label, Vector2 pos, Vector2 size,
            Emphasis emphasis, UnityEngine.Events.UnityAction onClick = null)
        {
            // 触摸目标下限：XR 手柄射线点击的可靠命中高度不低于 56dp（V4.0 §UI 规范）。
            // 调用方给更矮的值时统一抬到 56，避免"看起来能点、实际点不中"。
            if (size.y < MinTouchHeight) size.y = MinTouchHeight;
            Color background = emphasis == Emphasis.Primary ? Gold
                : emphasis == Emphasis.Ghost
                    ? (IsDark ? new Color(1f, 1f, 1f, 0.05f) : new Color(0f, 0f, 0f, 0.04f))
                    : Control;
            var go = Surface(parent, name, pos, size, CornerControl, background, border: true, shadow: false);
            var button = go.AddComponent<Button>();
            button.targetGraphic = go.GetComponent<Image>();
            var colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = emphasis == Emphasis.Primary
                ? new Color(1.06f, 1.06f, 1.06f, 1f) : new Color(1.28f, 1.28f, 1.28f, 1f);
            colors.pressedColor = new Color(0.86f, 0.86f, 0.86f, 1f);
            colors.disabledColor = Disabled;
            colors.fadeDuration = 0.08f;
            button.colors = colors;
            var text = RuntimeUiFactory.CreateTmpLabel(go.transform, "Label", label, (int)Control22,
                Vector2.zero, size, emphasis == Emphasis.Primary ? GoldText : TextPrimary);
            text.fontStyle = TMPro.FontStyles.Bold;
            text.raycastTarget = false;
            if (onClick != null) button.onClick.AddListener(onClick);
            return button;
        }

        /// <summary>水平细分割线。</summary>
        public static GameObject Divider(Transform parent, float y, float width)
        {
            var go = new GameObject("Divider", typeof(RectTransform), typeof(Image));
            go.layer = LayerMask.NameToLayer("UI");
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchoredPosition = new Vector2(0f, y);
            rt.sizeDelta = new Vector2(width, 1f);
            var img = go.GetComponent<Image>();
            img.color = Hairline;
            img.raycastTarget = false;
            return go;
        }
    }
}
