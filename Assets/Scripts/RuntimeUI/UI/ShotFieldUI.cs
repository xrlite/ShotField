using System;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;
namespace ShotField.RuntimeUI
{
    public static class ShotFieldUI
    {
        public enum ButtonKind { Primary, Secondary, Text }
        public enum IconId { Play, Close, Menu }
        public const float MetersPerPixel = 0.0020f;
        public const float PanelOpacity = 0.94f;
        public const float PanelCornerPixels = 28f;
        public const float ButtonCornerPixels = 16f;
        public const float HighlightHeightPixels = 10f;
        public const float BorderWidthPixels = 1.5f;
        public const float ShadowOpacity = 0.35f;
        public const int H1 = 30;
        public const int H2 = 23;
        public const int Body = 18;
        public const int Caption = 16;
        public const int PrimaryHeightPixels = 56;
        public const int SecondaryHeightPixels = 48;
        public const int MinimumTargetPixels = 44;
        public const int MinimumCenterSpacingPixels = 60;
        public const int MinimumGapPixels = 16;
        public const int MaximumHanCharactersPerLine = 9;
        public const int IconPixels = 24;
        public const float HoverScale = HoverMotion.HoverScale;
        public const float HoverSeconds = HoverMotion.HoverInDuration;
        public const bool HoverPlaysSound = false;
        public const float PressScale = HoverMotion.PressScale;
        public const float PressSeconds = HoverMotion.PressDuration;
        public const float PressBorderPixels = 1.5f;
        public const float OpenStartScale = 0.88f;
        public const float OpenEndScale = 1f;
        public const float OpenSeconds = 0.22f;
        public static readonly Color Graphite = new Color(35f / 255f, 38f / 255f, 43f / 255f, PanelOpacity);
        public static readonly Color Ivory = new Color32(242, 239, 233, 255);
        public static readonly Color Silver = new Color32(138, 143, 150, 255);
        public static readonly Color Champagne = new Color32(201, 169, 97, 255);
        public static readonly Color PressBorder = Champagne;
        public static readonly Color TopHighlight = new Color(1f, 0.96f, 0.88f, 0.45f);
        public static readonly Color GlassBorder = new Color(1f, 0.95f, 0.86f, 0.30f);
        public static readonly Color Shadow = new Color(0.085f, 0.067f, 0.048f, ShadowOpacity);
        private static readonly Sprite[] SolidIcons = new Sprite[3];
        public static float ToMeters(float pixels) => pixels * MetersPerPixel;
        public static Vector2 ToMeters(Vector2 pixels) => pixels * MetersPerPixel;
        public static RectTransform CreateWorldCanvas(Transform parent, Camera camera, Vector2 size)
        {
            var root = new GameObject("ShotFieldWorldCanvas", typeof(RectTransform), typeof(Canvas),
                typeof(TrackedDeviceGraphicRaycaster));
            var rect = (RectTransform)root.transform;
            rect.SetParent(parent, false);
            rect.sizeDelta = size;
            rect.localScale = Vector3.one * MetersPerPixel;
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = camera;
            return rect;
        }
        public static RectTransform CreatePanel(Transform parent, Vector2 size, float cornerRadius = PanelCornerPixels)
        {
            var panel = RuntimeUiFactory.CreatePanel(parent, "Panel", Graphite, Vector2.zero, size);
            var image = panel.GetComponent<Image>();
            ApplyGlass(image, Graphite, cornerRadius);
            image.raycastTarget = false;
            var shadow = RuntimeUiFactory.CreatePanel(panel.transform, "ShadowQuad", Shadow,
                new Vector2(0f, -size.y * 0.5f - 14f), new Vector2(size.x * 0.80f, 16f));
            shadow.GetComponent<Image>().raycastTarget = false;
            shadow.transform.localPosition += Vector3.forward * 2f;
            var motion = panel.AddComponent<SpatialUiMotion>();
            motion.startScale = OpenStartScale;
            motion.openDuration = OpenSeconds;
            return (RectTransform)panel.transform;
        }
        public static TMP_Text CreateTitle(Transform parent, string text, Vector2 position, Vector2 size,
            bool subheading = false) => RuntimeUiFactory.CreateTmpLabel(parent, "Title", text,
                subheading ? H2 : H1, position, size, Ivory, FontStyle.Bold);
        public static TMP_Text CreateBody(Transform parent, string text, Vector2 position, Vector2 size) =>
            RuntimeUiFactory.CreateTmpLabel(parent, "Body", text, Body, position, size, Ivory);
        public static TMP_Text CreateCaption(Transform parent, string text, Vector2 position, Vector2 size) =>
            RuntimeUiFactory.CreateTmpLabel(parent, "Caption", text, Caption, position, size, Silver);
        public static Button CreateButton(Transform parent, ButtonKind kind, string label, Vector2 position,
            float width, UnityAction onClick = null)
        {
            ValidateButtonLabel(label);
            bool primary = kind == ButtonKind.Primary;
            var size = new Vector2(Mathf.Max(MinimumTargetPixels, width),
                primary ? PrimaryHeightPixels : SecondaryHeightPixels);
            var fill = primary ? Champagne : Graphite;
            var button = CreateTarget(parent, kind + "Button", position, size, fill,
                kind != ButtonKind.Text, onClick);
            var ink = primary ? new Color(Graphite.r, Graphite.g, Graphite.b) :
                kind == ButtonKind.Text ? Silver : Ivory;
            RuntimeUiFactory.CreateTmpLabel(button.transform, "Label", label, Body, Vector2.zero,
                size, ink, primary ? FontStyle.Bold : FontStyle.Normal);
            return button;
        }
        public static Button CreateIconButton(Transform parent, IconId iconId, Vector2 size, Vector2 position = default,
            UnityAction onClick = null)
        {
            size = Vector2.Max(size, Vector2.one * MinimumTargetPixels);
            var button = CreateTarget(parent, iconId + "Button", position, size, Graphite, true, onClick);
            var graphic = new GameObject("SolidIcon", typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)graphic.transform;
            rect.SetParent(button.transform, false);
            rect.sizeDelta = Vector2.one * IconPixels;
            var icon = graphic.GetComponent<Image>();
            icon.sprite = GetSolidIcon(iconId);
            icon.raycastTarget = false;
            return button;
        }
        private static Button CreateTarget(Transform parent, string name, Vector2 position, Vector2 size,
            Color tint, bool useGlass, UnityAction onClick)
        {
            var panel = RuntimeUiFactory.CreatePanel(parent, name, useGlass ? tint : Color.clear, position, size);
            var image = panel.GetComponent<Image>();
            if (useGlass) ApplyGlass(image, tint, ButtonCornerPixels);
            var button = panel.AddComponent<Button>();
            button.targetGraphic = image;
            button.transition = Selectable.Transition.None;
            if (onClick != null) button.onClick.AddListener(onClick);
            return button;
        }
        private static void ApplyGlass(Image image, Color color, float radius)
        {
            var glass = SpatialGlass.Apply(image, color, radius);
            if (glass == null) return;
            glass.SetFloat("_BorderWidth", BorderWidthPixels);
            glass.SetFloat("_HighlightHeight", HighlightHeightPixels);
            glass.SetFloat("_InnerGlow", 0f);
            image.gameObject.AddComponent<ShotFieldGlassFade>().Bind(image, glass, color);
        }
        private static void ValidateButtonLabel(string label)
        {
            if (string.IsNullOrWhiteSpace(label)) throw new ArgumentException("按钮需要可读文案。", nameof(label));
            int han = 0;
            foreach (char value in label)
            {
                if (value == '\n') han = 0;
                else if (value is (>= '\u3400' and <= '\u4dbf') or (>= '\u4e00' and <= '\u9fff') or (>= '\uf900' and <= '\ufaff')) han++;
                if (han > MaximumHanCharactersPerLine)
                    throw new ArgumentException("按钮每行最多九个汉字。", nameof(label));
            }
        }
        private static Sprite GetSolidIcon(IconId id)
        {
            int index = (int)id;
            if (index < 0 || index >= SolidIcons.Length) throw new ArgumentOutOfRangeException(nameof(id));
            if (SolidIcons[index] != null) return SolidIcons[index];
            var image = new Texture2D(IconPixels, IconPixels, TextureFormat.RGBA32, false)
            { name = id + "SolidIcon", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[IconPixels * IconPixels];
            for (int y = 0; y < IconPixels; y++)
            for (int x = 0; x < IconPixels; x++)
                if (InsideIcon(id, x, y)) pixels[y * IconPixels + x] = Silver;
            image.SetPixels32(pixels);
            image.Apply(false, true);
            return SolidIcons[index] = Sprite.Create(image, new Rect(0, 0, IconPixels, IconPixels),
                new Vector2(0.5f, 0.5f), IconPixels, 0, SpriteMeshType.FullRect);
        }
        private static bool InsideIcon(IconId id, int x, int y) => id switch
        {
            IconId.Play => x is >= 6 and <= 20 && Mathf.Abs(y - 11.5f) <= (21 - x) * 0.64f,
            IconId.Close => x is >= 5 and <= 18 && y is >= 5 and <= 18 &&
                            (Mathf.Abs(x - y) <= 2 || Mathf.Abs(x + y - 23) <= 2),
            IconId.Menu => x is >= 4 and <= 19 && y is (>= 4 and <= 7) or (>= 10 and <= 13) or (>= 16 and <= 19),
            _ => false
        };
    }
    // SpatialGlass 不读取顶点颜色，单独同步 CanvasGroup 淡入。
    internal sealed class ShotFieldGlassFade : MonoBehaviour
    {
        private Image image;
        private Material glass;
        private Color tint;
        private float lastAlpha = -1f;
        public void Bind(Image target, Material material, Color color)
        {
            image = target;
            glass = material;
            tint = color;
        }
        private void LateUpdate()
        {
            if (glass == null) return;
            float alpha = image.canvasRenderer.GetInheritedAlpha();
            if (alpha == lastAlpha) return;
            lastAlpha = alpha;
            glass.SetColor("_BaseColor", WithOpacity(tint, alpha));
            glass.SetColor("_BorderColor", WithOpacity(ShotFieldUI.GlassBorder, alpha));
            glass.SetColor("_HighlightColor", WithOpacity(ShotFieldUI.TopHighlight, alpha));
        }
        private static Color WithOpacity(Color color, float alpha) =>
            new Color(color.r, color.g, color.b, color.a * alpha);
    }
}
