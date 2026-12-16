using UnityEngine;
using UnityEngine.UI;
using TMPro;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.UI;
namespace ShotField.RuntimeUI
{
    /// <summary>独立 WorldSpace 积木卡：壳、抓取、边缘缩放、距离吸附与注册。</summary>
    public sealed partial class SpatialBlockCard : MonoBehaviour
    {
        public string CardId { get; private set; } = "";
        public string Title { get; private set; } = "";
        public Vector2 PixelSize { get; private set; } = new Vector2(620f, 420f);
        public Canvas Canvas { get; private set; }
        public RectTransform ContentRoot { get; private set; }
        public BlockPanelSlot Slot { get; private set; }
        public BlockPanelRegistry Registry { get; private set; }
        public Transform HeadAnchor { get; private set; }
        public bool IsOpen { get; private set; }
        public bool IsGrabbed { get; private set; }
        public float CurrentDistance { get; private set; } = 1.25f;
        public float MinDistance = 0.70f;
        public float MaxDistance = 3.00f;
        public float[] DistanceSteps = { 0.80f, 1.00f, 1.25f, 1.40f, 1.55f, 2.00f, 2.60f };
        private XRGrabInteractable _grab;
        private TrackedDeviceGraphicRaycaster _raycaster;
        private Pose _grabStart;
        private RectTransform _gripBand;
        private RectTransform _grabPill;
        private RectTransform _border;
        private Image _cardBackground;
        public bool CleanMode { get; private set; }
        public event System.Action<Vector2> Resized;
        public System.Action<SpatialBlockCard> OnRecenterFallback;
        public static SpatialBlockCard Create(Transform parent, string id, string title,
            Vector2 pixelSize, int order, BlockPanelRegistry registry, Transform headAnchor)
        {
            var go = new GameObject("Card_" + id, typeof(RectTransform), typeof(Canvas),
                typeof(Image), typeof(TrackedDeviceGraphicRaycaster), typeof(BoxCollider),
                typeof(Rigidbody), typeof(XRGrabInteractable), typeof(BlockPanelSlot),
                typeof(SpatialBlockCard));
            go.transform.SetParent(parent, false);
            var card = go.GetComponent<SpatialBlockCard>();
            card.CardId = id; card.Title = title; card.PixelSize = pixelSize;
            card.CurrentDistance = card.DefaultDistance();
            card.Registry = registry; card.HeadAnchor = headAnchor;
            card.Build(order);
            go.SetActive(false);
            return card;
        }
        private void Build(int order)
        {
            Canvas = GetComponent<Canvas>();
            Canvas.renderMode = RenderMode.WorldSpace;
            Canvas.worldCamera = Camera.main;
            Canvas.sortingOrder = 3200 + order;
            var rt = (RectTransform)transform;
            rt.sizeDelta = PixelSize; rt.localScale = Vector3.one * 0.001f; rt.pivot = new Vector2(0.5f, 0.5f);
            var background = GetComponent<Image>();
            _cardBackground = background;
            SpatialUiKit.ApplyGlassSurface(background, SpatialUiKit.Window, 24,
                SpatialUiKit.TokenRole.Window);
            background.raycastTarget = false;
            Slot = GetComponent<BlockPanelSlot>(); Slot.panelId = CardId; Slot.sizeMeters = PixelSize * 0.001f; Slot.order = order;
            Slot.preferredDistance = CurrentDistance;
            var body = GetComponent<Rigidbody>(); body.isKinematic = true; body.useGravity = false;
            var collider = GetComponent<BoxCollider>();
            collider.size = new Vector3(180f, 48f, 20f); collider.center = new Vector3(0f, -PixelSize.y * 0.5f + 11f, 10f);
            _raycaster = GetComponent<TrackedDeviceGraphicRaycaster>();
            _raycaster.checkFor3DOcclusion = false;
            if (Application.isEditor && !UnityEngine.XR.XRSettings.isDeviceActive)
                gameObject.AddComponent<GraphicRaycaster>();
            _grab = GetComponent<XRGrabInteractable>();
            _grab.movementType = XRGrabInteractable.MovementType.Instantaneous; _grab.throwOnDetach = false;
            _grab.trackPosition = true; _grab.trackRotation = true;
            _grab.selectEntered.AddListener(OnGrabEnter); _grab.selectExited.AddListener(OnGrabExit);
            BuildHeader(); BuildContent(); BuildScaleHandle(); BuildGrabPill(); BuildTopSheen();
            SpatialUiKit.ForceOnTop(gameObject);
        }

        private void BuildHeader()
        {
            var header = RuntimeUiFactory.CreatePanel(transform, "GripBand",
                new Color(0.16f, 0.18f, 0.20f, 0f),
                new Vector2(0f, (PixelSize.y - 64f) * 0.5f), new Vector2(PixelSize.x, 64f));
            _gripBand = (RectTransform)header.transform;
            header.GetComponent<Image>().raycastTarget = false;
            var rule = RuntimeUiFactory.CreatePanel(header.transform, "Rule",
                SpatialUiKit.Hairline, new Vector2(0f, -31f), new Vector2(PixelSize.x - 48f, 1f));
            rule.GetComponent<Image>().raycastTarget = false;
            var title = RuntimeUiFactory.CreateTmpLabel(header.transform, "Title", Title, (int)SpatialUiKit.Section,
                new Vector2(-42f, 0f), new Vector2(PixelSize.x - 240f, 44f), SpatialUiKit.TextPrimary, FontStyle.Bold);
            title.alignment = TextAlignmentOptions.MidlineLeft;
            var recenter = SpatialUiKit.Button(header.transform, "RecenterCardBtn", "归位",
                new Vector2(PixelSize.x * 0.5f - 166f, 0f), new Vector2(88f, SpatialUiKit.MinTouchHeight),
                SpatialUiKit.Emphasis.Ghost, Recenter);
            var recenterTxt = recenter.GetComponentInChildren<TMP_Text>();
            if (recenterTxt != null) recenterTxt.fontSize = SpatialUiKit.Subtitle;
            var close = SpatialUiKit.Button(header.transform, "CloseCardBtn", "收起",
                new Vector2(PixelSize.x * 0.5f - 70f, 0f), new Vector2(88f, SpatialUiKit.MinTouchHeight),
                SpatialUiKit.Emphasis.Ghost, CloseCard);
            var closeTxt = close.GetComponentInChildren<TMP_Text>();
            if (closeTxt != null) closeTxt.fontSize = SpatialUiKit.Subtitle;
        }
        private void CloseCard()
        {
            var workspace = FindAnyObjectByType<ThreeCardWorkspace>();
            if (workspace?.GetCard(CardId) != this) { SetOpen(false); return; }
            workspace.ToggleCard(CardId);
            if (CardId == ThreeCardWorkspace.TimelineId &&
                workspace.CurrentPresentation == ThreeCardWorkspace.Presentation.Scene)
                FindAnyObjectByType<DirectorDockPanel>()?.OpenTab(3);
        }
        private void BuildContent()
        {
            var go = new GameObject("Content", typeof(RectTransform)); go.transform.SetParent(transform, false);
            ContentRoot = (RectTransform)go.transform; ContentRoot.anchorMin = Vector2.zero; ContentRoot.anchorMax = Vector2.one;
            ContentRoot.offsetMin = new Vector2(16f, 16f); ContentRoot.offsetMax = new Vector2(-16f, -64f);
        }
        public void SetCleanMode(bool clean)
        {
            if (CleanMode == clean) return;
            CleanMode = clean;
            if (_cardBackground != null) _cardBackground.enabled = !clean;
            if (_border != null) _border.gameObject.SetActive(!clean);
            if (_gripBand != null) _gripBand.gameObject.SetActive(!clean);
            if (_grabPill != null) _grabPill.gameObject.SetActive(!clean);
            var sheen = transform.Find("TopSheen");
            if (sheen != null) sheen.gameObject.SetActive(!clean);
            var scale = transform.Find("ScaleHandle");
            if (scale != null) scale.gameObject.SetActive(!clean);
            if (ContentRoot != null)
            {
                ContentRoot.offsetMin = clean ? Vector2.zero : new Vector2(16f, 16f);
                ContentRoot.offsetMax = clean ? Vector2.zero : new Vector2(-16f, -64f);
            }
        }
        public void SetOpen(bool open)
        {
            if (IsOpen == open) return;
            IsOpen = open; gameObject.SetActive(open);
            // 卡面内容普遍在 Create 之后才填（监视器文字、时间轴轨道、属性行），
            // 那批图元不会经过 Build 里的 ForceOnTop，仍是 UI/Default + ZTest LEqual，
            // 于是会被台面/店面直接压住——「UI 藏在建筑底下」就是这么来的。
            // 每次打开时整棵重刷一次最前材质，新增内容也一并覆盖。
            if (open) SpatialUiKit.ForceOnTop(gameObject);
            if (open) { if (Registry != null) Registry.Register(Slot); Layout(); }
            else if (Registry != null) Registry.Unregister(Slot);
        }
        public void Layout()
        {
            if (!IsOpen || Registry == null) return;
            Registry.Layout();
            CurrentDistance = Slot != null && Slot.preferredDistance > 0.01f ? Slot.preferredDistance : Registry.CurrentDistance;
        }
        public void SetSize(Vector2 size)
        {
            PixelSize = new Vector2(Mathf.Clamp(size.x, 560f, 1440f), Mathf.Clamp(size.y, 380f, 860f));
            ((RectTransform)transform).sizeDelta = PixelSize;
            if (_border != null) _border.sizeDelta = PixelSize + new Vector2(2f, 2f);
            if (Slot != null) Slot.sizeMeters = PixelSize * transform.localScale.x;
            if (_gripBand != null)
            {
                _gripBand.anchoredPosition = new Vector2(0f, (PixelSize.y - 64f) * 0.5f);
                _gripBand.sizeDelta = new Vector2(PixelSize.x, 64f);
                var recenterBtn = _gripBand.Find("RecenterCardBtn") as RectTransform;
                if (recenterBtn != null) recenterBtn.anchoredPosition = new Vector2(PixelSize.x * 0.5f - 166f, 0f);
                var closeBtn = _gripBand.Find("CloseCardBtn") as RectTransform;
                if (closeBtn != null) closeBtn.anchoredPosition = new Vector2(PixelSize.x * 0.5f - 70f, 0f);
                var rule = _gripBand.Find("Rule") as RectTransform;
                if (rule != null) rule.sizeDelta = new Vector2(PixelSize.x - 48f, 1f);
            }
            if (_grabPill != null)
                _grabPill.anchoredPosition = new Vector2(0f, -PixelSize.y * 0.5f + 11f);
            var col = GetComponent<BoxCollider>();
            if (col != null)
            {
                col.size = new Vector3(180f, 48f, 20f);
                col.center = new Vector3(0f, -PixelSize.y * 0.5f + 11f, 10f);
            }
            Registry?.Layout();
            Resized?.Invoke(PixelSize);
        }
        private void OnDestroy()
        {
            if (_grab != null) { _grab.selectEntered.RemoveListener(OnGrabEnter); _grab.selectExited.RemoveListener(OnGrabExit); }
            if (Registry != null) Registry.Unregister(Slot);
        }
    }
}
