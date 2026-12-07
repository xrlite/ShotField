using UnityEngine;
using UnityEngine.UI;

namespace ShotField.RuntimeUI
{
    /// <summary>监看卡内容：直接消费 SpatialMonitor 的真实 RenderTexture，不抢相机。</summary>
    public sealed partial class MonitorCardView : MonoBehaviour
    {
        private SpatialBlockCard _card;
        private SpatialMonitor _monitor;
        private SpatialWorkbench _workbench;
        private RawImage _display;
        private AspectRatioFitter _feedAspect;
        private TMPro.TMP_Text _status;
        private TMPro.TMP_Text _expandLabel;
        private bool _isLarge;
        private GameObject _framingGrid;
        private TMPro.TMP_Text _framingBadge;

        public bool FeedBound { get; private set; }
        public string SourceCameraName { get; private set; } = "";

        public void Bind(SpatialBlockCard card, SpatialMonitor monitor,
            ThreeCardWorkspace workspace = null, DirectorTimeline timeline = null)
        {
            _card = card;
            _monitor = monitor;
            _workspace = workspace;
            _workspaceTimeline = timeline;
            Build();
        }

        private void Build()
        {
            if (_card == null || _card.ContentRoot == null) return;
            var root = _card.ContentRoot;
            var viewport = new GameObject("MonitorFeedViewport", typeof(RectTransform));
            viewport.transform.SetParent(root, false);
            var rt = (RectTransform)viewport.transform;
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.offsetMin = new Vector2(0f, 68f);
            rt.offsetMax = Vector2.zero;
            var displayGo = new GameObject("MonitorFeed", typeof(RectTransform), typeof(RawImage), typeof(AspectRatioFitter));
            displayGo.layer = LayerMask.NameToLayer("UI");
            displayGo.transform.SetParent(viewport.transform, false);
            _display = displayGo.GetComponent<RawImage>();
            _feedAspect = displayGo.GetComponent<AspectRatioFitter>();
            _feedAspect.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            _feedAspect.aspectRatio = 16f / 9f;
            _display.color = Color.white;
            _display.raycastTarget = false;

            _workbench = FindAnyObjectByType<SpatialWorkbench>();
            var barGo = new GameObject("MonitorToolbar", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            barGo.layer = LayerMask.NameToLayer("UI");
            barGo.transform.SetParent(root, false);
            var barRt = (RectTransform)barGo.transform;
            barRt.anchorMin = new Vector2(0f, 0f); barRt.anchorMax = new Vector2(1f, 0f);
            barRt.offsetMin = new Vector2(4f, 4f); barRt.offsetMax = new Vector2(-4f, 60f);
            var hlg = barGo.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 6f;
            hlg.childControlWidth = false;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = true;

            _status = RuntimeUiFactory.CreateTmpLabel(barGo.transform, "Status", "监看板",
                (int)SpatialUiKit.Caption, Vector2.zero, new Vector2(116f, SpatialUiKit.MinTouchHeight),
                SpatialUiKit.TextSecondary);
            _status.alignment = TMPro.TextAlignmentOptions.MidlineLeft;
            ToolBtn(barGo.transform, "AspectWide", "16:9", 76f, () => _monitor?.SetAspect(false));
            ToolBtn(barGo.transform, "AspectPortrait", "9:16", 76f, () => _monitor?.SetAspect(true));
            if (_workspace != null)
                ToolBtn(barGo.transform, "CameraInspectBtn", "参数", 76f, _workspace.InspectCurrentCamera);
            else
                ToolBtn(barGo.transform, "RefreshFeed", "刷新", 76f, () => _monitor?.RequestRender());
            ToolBtn(barGo.transform, "ReviewVideo", "成片", 76f, () => _workbench?.PlayReviewVideo(_workbench.reviewVideoSource));
            var expandBtn = ToolBtn(barGo.transform, "ExpandMonitorBtn", "大屏", 76f, ToggleLargeMode);
            _expandLabel = expandBtn.GetComponentInChildren<TMPro.TMP_Text>();
            BuildReviewWall(root, barGo.transform);
            BuildWorkspaceControls(root, barGo.transform);

            if (_monitor != null && _monitor.sourceCamera != null)
                SourceCameraName = _monitor.sourceCamera.name;
            if (_monitor != null) BindFeed();
        }

        private static Button ToolBtn(Transform parent, string name, string label, float width,
            UnityEngine.Events.UnityAction onClick)
        {
            var btn = SpatialUiKit.Button(parent, name, label, Vector2.zero,
                new Vector2(width, SpatialUiKit.MinTouchHeight), SpatialUiKit.Emphasis.Secondary, onClick);
            var txt = btn.GetComponentInChildren<TMPro.TMP_Text>();
            if (txt != null) txt.fontSize = SpatialUiKit.Caption;
            return btn;
        }

        private void ToggleLargeMode()
        {
            if (_card == null) return;
            _isLarge = !_isLarge;
            _card.SetSize(_isLarge ? new Vector2(1280f, 760f) : new Vector2(960f, 580f));
            if (_expandLabel != null) _expandLabel.text = _isLarge ? "标准" : "大屏";
        }

        public void SetFramingOverlay(bool visible, string badgeText)
        {
            if (_display == null) return;
            if (_framingGrid == null)
            {
                _framingGrid = new GameObject("MonitorFramingGrid", typeof(RectTransform));
                _framingGrid.transform.SetParent(_display.transform, false);
                var grt = (RectTransform)_framingGrid.transform;
                grt.anchorMin = Vector2.zero; grt.anchorMax = Vector2.one;
                grt.offsetMin = Vector2.zero; grt.offsetMax = Vector2.zero;
                Color lc = new Color(0.95f, 0.94f, 0.91f, 0.55f);
                AddGridLine(_framingGrid.transform, "H1", new Vector2(0f, 0.332f), new Vector2(1f, 0.336f), lc);
                AddGridLine(_framingGrid.transform, "H2", new Vector2(0f, 0.664f), new Vector2(1f, 0.668f), lc);
                AddGridLine(_framingGrid.transform, "V1", new Vector2(0.332f, 0f), new Vector2(0.336f, 1f), lc);
                AddGridLine(_framingGrid.transform, "V2", new Vector2(0.664f, 0f), new Vector2(0.668f, 1f), lc);
                _framingBadge = RuntimeUiFactory.CreateTmpLabel(_framingGrid.transform, "Badge", "",
                    (int)SpatialUiKit.Caption, new Vector2(0f, 92f), new Vector2(400f, 30f), SpatialUiKit.Gold);
            }
            _framingGrid.SetActive(visible);
            if (_framingBadge != null && !string.IsNullOrEmpty(badgeText)) _framingBadge.text = badgeText;
        }

        private static void AddGridLine(Transform parent, string name, Vector2 min, Vector2 max, Color col)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.layer = LayerMask.NameToLayer("UI");
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.color = col; img.raycastTarget = false;
            var rt = (RectTransform)go.transform;
            rt.anchorMin = min; rt.anchorMax = max;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
        }

        private void LateUpdate()
        {
            if (_display == null) return;
            if (_monitor == null) { SyncWorkspacePlayback(); return; }
            BindFeed();
            SyncWorkspacePlayback();
        }

        /// <summary>绑定监看贴图。Build 末尾先调一次，避免卡片打开首帧是空白色块。</summary>
        private void BindFeed()
        {
            var feed = _monitor.Feed;
            if (_display.texture != feed)
            {
                _display.texture = feed;
                if (feed != null) _feedAspect.aspectRatio = (float)feed.width / feed.height;
            }
            FeedBound = feed != null;
            if (_status != null)
                _status.text = FeedBound ? (_monitor.IsPortrait ? "取景 · 9:16" : "取景 · 16:9") : "等待取景";
        }
    }
}
