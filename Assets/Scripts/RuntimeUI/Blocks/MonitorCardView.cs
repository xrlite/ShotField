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
        private GameObject _framingGrid;
        private TMPro.TMP_Text _framingBadge;

        public bool FeedBound { get; private set; }
        public string SourceCameraName { get; private set; } = "";

        public void Bind(SpatialBlockCard card, SpatialMonitor monitor)
        {
            _card = card;
            _monitor = monitor;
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
            rt.offsetMin = new Vector2(0f, 96f);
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
            barRt.offsetMin = new Vector2(4f, 40f); barRt.offsetMax = new Vector2(-4f, 88f);
            var hlg = barGo.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 8f; hlg.childControlWidth = true; hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true; hlg.childForceExpandHeight = true;

            RuntimeUiFactory.CreateTmpButton(barGo.transform, "AspectWide", "16:9", Vector2.zero, new Vector2(100f, 44f), onClick: () => _monitor?.SetAspect(false));
            RuntimeUiFactory.CreateTmpButton(barGo.transform, "AspectPortrait", "9:16", Vector2.zero, new Vector2(100f, 44f), onClick: () => _monitor?.SetAspect(true));
            RuntimeUiFactory.CreateTmpButton(barGo.transform, "RefreshFeed", "刷新", Vector2.zero, new Vector2(96f, 44f), onClick: () => _monitor?.RequestRender());
            RuntimeUiFactory.CreateTmpButton(barGo.transform, "ExportReference", "导出参考包", Vector2.zero, new Vector2(116f, 44f), onClick: () => _workbench?.ExportReferencePackage());
            RuntimeUiFactory.CreateTmpButton(barGo.transform, "ReviewVideo", "成片对照", Vector2.zero, new Vector2(108f, 44f), onClick: () => _workbench?.PlayReviewVideo(_workbench.reviewVideoSource));
            BuildReviewWall(root);

            var statusGo = RuntimeUiFactory.CreateTmpLabel(root, "Status", "监看板", 18,
                Vector2.zero, new Vector2(300f, 32f), new Color(0.61f, 0.63f, 0.67f));
            _status = statusGo;
            var srt = statusGo.rectTransform;
            srt.anchorMin = new Vector2(0f, 0f); srt.anchorMax = new Vector2(0.34f, 0f);
            srt.offsetMin = new Vector2(6f, 4f); srt.offsetMax = new Vector2(0f, 36f);

            var sizeBar = new GameObject("MonitorSizeBar", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            sizeBar.layer = LayerMask.NameToLayer("UI");
            sizeBar.transform.SetParent(root, false);
            var sbrt = (RectTransform)sizeBar.transform;
            sbrt.anchorMin = new Vector2(0.35f, 0f); sbrt.anchorMax = new Vector2(1f, 0f);
            sbrt.offsetMin = new Vector2(0f, 2f); sbrt.offsetMax = new Vector2(-4f, 36f);
            var shlg = sizeBar.GetComponent<HorizontalLayoutGroup>();
            shlg.spacing = 6f; shlg.childControlWidth = true; shlg.childControlHeight = true;
            shlg.childForceExpandWidth = true; shlg.childForceExpandHeight = true;
            RuntimeUiFactory.CreateTmpButton(sizeBar.transform, "NearMonitorBtn", "拉近", Vector2.zero, new Vector2(54f, 32f), onClick: () => MoveMonitor(-0.15f));
            RuntimeUiFactory.CreateTmpButton(sizeBar.transform, "FarMonitorBtn", "推远", Vector2.zero, new Vector2(54f, 32f), onClick: () => MoveMonitor(0.15f));
            RuntimeUiFactory.CreateTmpButton(sizeBar.transform, "ShrinkMonitorBtn", "缩小", Vector2.zero, new Vector2(64f, 32f), onClick: () => ResizeMonitor(-120f));
            RuntimeUiFactory.CreateTmpButton(sizeBar.transform, "ExpandMonitorBtn", "放大", Vector2.zero, new Vector2(64f, 32f), onClick: () => ResizeMonitor(120f));
            RuntimeUiFactory.CreateTmpButton(sizeBar.transform, "ResetLayoutBtn", "复原", Vector2.zero, new Vector2(64f, 32f), onClick: () => FindAnyObjectByType<ThreeCardWorkspace>()?.ResetLayout());

            if (_monitor != null && _monitor.sourceCamera != null)
                SourceCameraName = _monitor.sourceCamera.name;
        }

        private void MoveMonitor(float delta)
        {
            if (_card == null || _card.HeadAnchor == null) return;
            float distance = Vector3.Distance(_card.transform.position, _card.HeadAnchor.position);
            _card.SetDistance(Mathf.Clamp(distance + delta, 0.90f, 2f));
        }

        private void ResizeMonitor(float delta)
        {
            if (_card == null) return;
            var next = _card.PixelSize + new Vector2(delta, delta * 0.68f);
            _card.SetSize(next);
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
                _framingBadge = RuntimeUiFactory.CreateTmpLabel(_framingGrid.transform, "Badge", "", 16,
                    new Vector2(0f, 92f), new Vector2(400f, 28f), new Color32(201, 169, 97, 255));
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
            if (_display == null || _monitor == null) return;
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
