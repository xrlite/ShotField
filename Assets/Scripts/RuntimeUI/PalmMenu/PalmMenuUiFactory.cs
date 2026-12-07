using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace ShotField.RuntimeUI
{
    public readonly struct PalmMenuVisuals
    {
        public readonly Canvas Canvas;
        public readonly RectTransform ButtonRoot;
        public readonly Button ButtonPrefab;
        public readonly TMP_Text StatusLabel;

        public PalmMenuVisuals(Canvas canvas, RectTransform buttonRoot, Button buttonPrefab, TMP_Text statusLabel)
        {
            Canvas = canvas;
            ButtonRoot = buttonRoot;
            ButtonPrefab = buttonPrefab;
            StatusLabel = statusLabel;
        }

        public bool IsValid => Canvas != null && ButtonRoot != null && ButtonPrefab != null;
    }

    /// <summary>掌心菜单世界空间 UI 构建器：统一走 SpatialUiKit 令牌与圆角表面。</summary>
    public static class PalmMenuUiFactory
    {
        public const float PanelWidth = 328f;
        public const float PanelHeight = 296f;
        public const float PixelsPerMeter = 1000f;

        public const float ButtonWidth = 136f;
        public const float ButtonHeight = SpatialUiKit.MinTouchHeight;
        public const float HeaderHeight = 40f;
        public const float StatusHeight = 32f;

        public static PalmMenuVisuals Build(Transform parent, string canvasName = "PalmMenu_Canvas")
        {
            var root = new GameObject(canvasName, typeof(RectTransform), typeof(Canvas),
                typeof(TrackedDeviceGraphicRaycaster));
            root.layer = LayerMask.NameToLayer("UI");
            if (parent != null) root.transform.SetParent(parent, false);

            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = Camera.main;
            canvas.enabled = false;
            canvas.overrideSorting = true;
            canvas.sortingOrder = 3400;
            if (Application.isEditor && !UnityEngine.XR.XRSettings.isDeviceActive)
                root.AddComponent<GraphicRaycaster>();

            var rootRt = (RectTransform)root.transform;
            rootRt.sizeDelta = new Vector2(PanelWidth, PanelHeight);
            rootRt.localScale = Vector3.one * (1f / PixelsPerMeter);
            rootRt.pivot = new Vector2(0.5f, 0.5f);

            var bg = SpatialUiKit.Surface(root.transform, "PalmBg", Vector2.zero,
                new Vector2(PanelWidth, PanelHeight), SpatialUiKit.CornerWindow,
                SpatialUiKit.Window, border: true, shadow: true, useGlass: true,
                role: SpatialUiKit.TokenRole.Window);
            bg.GetComponent<Image>().raycastTarget = true;

            CreateHeader(root.transform);
            var buttonRoot = CreateButtonRoot(root.transform);
            var status = RuntimeUiFactory.CreateTmpLabel(
                root.transform, "Status", "", (int)SpatialUiKit.Caption,
                new Vector2(0f, -124f), new Vector2(PanelWidth - 32f, StatusHeight),
                SpatialUiKit.TextSecondary);
            status.alignment = TextAlignmentOptions.Center;

            var prefab = CreateButtonTemplate(root.transform);
            return new PalmMenuVisuals(canvas, buttonRoot, prefab, status);
        }

        private static void CreateHeader(Transform parent)
        {
            var title = RuntimeUiFactory.CreateTmpLabel(
                parent, "Title", "随身导演", (int)SpatialUiKit.Body,
                new Vector2(0f, 122f), new Vector2(PanelWidth - 40f, HeaderHeight),
                SpatialUiKit.TextPrimary);
            title.fontStyle = FontStyles.Bold;
            title.alignment = TextAlignmentOptions.MidlineLeft;
        }

        private static RectTransform CreateButtonRoot(Transform parent)
        {
            var go = new GameObject("ButtonRoot", typeof(RectTransform));
            go.layer = LayerMask.NameToLayer("UI");
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(PanelWidth - 24f, 196f);
            rt.anchoredPosition = new Vector2(0f, -4f);
            return rt;
        }

        private static Button CreateButtonTemplate(Transform parent)
        {
            var btn = SpatialUiKit.Button(
                parent, "ButtonTemplate", "条目", Vector2.zero,
                new Vector2(ButtonWidth, ButtonHeight), SpatialUiKit.Emphasis.Secondary);
            btn.gameObject.SetActive(false);
            return btn;
        }
    }
}
