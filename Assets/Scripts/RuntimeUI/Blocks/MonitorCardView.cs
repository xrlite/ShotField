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
            var displayGo = new GameObject("MonitorFeed", typeof(RectTransform), typeof(RawImage));
            displayGo.layer = LayerMask.NameToLayer("UI");
            displayGo.transform.SetParent(root, false);
            _display = displayGo.GetComponent<RawImage>();
            var rt = (RectTransform)displayGo.transform;
            rt.anchorMin = new Vector2(0f, 0.20f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            _display.color = Color.white;
            _display.raycastTarget = false;

            _workbench = FindAnyObjectByType<SpatialWorkbench>();
            RuntimeUiFactory.CreateTmpButton(root, "AspectWide", "16:9",
                new Vector2(-240f, -112f), new Vector2(108f, 48f),
                onClick: () => _monitor?.SetAspect(false));
            RuntimeUiFactory.CreateTmpButton(root, "AspectPortrait", "9:16",
                new Vector2(-120f, -112f), new Vector2(108f, 48f),
                onClick: () => _monitor?.SetAspect(true));
            RuntimeUiFactory.CreateTmpButton(root, "RefreshFeed", "刷新",
                new Vector2(0f, -112f), new Vector2(108f, 48f),
                onClick: () => _monitor?.RequestRender());
            RuntimeUiFactory.CreateTmpButton(root, "ExportReference", "导出参考包",
                new Vector2(120f, -112f), new Vector2(108f, 48f),
                onClick: () => _workbench?.ExportReferencePackage());
            RuntimeUiFactory.CreateTmpButton(root, "ReviewVideo", "成片对照",
                new Vector2(240f, -112f), new Vector2(108f, 48f),
                onClick: () => _workbench?.PlayReviewVideo(_workbench.reviewVideoSource));
            BuildReviewWall(root);

            _status = RuntimeUiFactory.CreateTmpLabel(root, "Status", "监看板", 18,
                new Vector2(-66f, -164f), new Vector2(428f, 32f),
                new Color(0.61f, 0.63f, 0.67f));
            if (_monitor != null && _monitor.sourceCamera != null)
                SourceCameraName = _monitor.sourceCamera.name;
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
            _display.texture = _monitor.Feed;
            FeedBound = _display.texture != null;
            if (_status != null)
                _status.text = FeedBound ? (_monitor.IsPortrait ? "导演取景  |  9:16" : "导演取景  |  16:9")
                    : "导演取景  |  等待信号";
        }
    }
}
