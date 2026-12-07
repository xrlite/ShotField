using System.Collections.Generic;
using ShotField.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ShotField.RuntimeUI
{
    public sealed partial class MonitorCardView
    {
        private GameObject _reviewPanel;
        private ScrollRect _reviewScroll;
        private RectTransform _reviewContent;
        private TMP_Text _reviewEmpty;
        private TMP_Text _reviewReceipt;
        private readonly List<GameObject> _reviewTiles = new List<GameObject>();

        public void ShowReviewWall(string receipt = null)
        {
            if (_reviewPanel == null || _workbench == null) return;
            if (!string.IsNullOrEmpty(receipt) && _reviewReceipt != null) _reviewReceipt.text = receipt;
            RefreshReviewWall();
            SetReviewMode(true);
        }

        public void ToggleReviewWall()
        {
            if (_reviewPanel == null) return;
            SetReviewMode(!_reviewPanel.activeSelf);
        }

        private void BuildReviewWall(Transform root, Transform toolbar)
        {
            ToolBtn(toolbar, "ReviewWallBtn", "回看墙", 94f, ToggleReviewWall);
            _reviewPanel = SpatialUiKit.Surface(root, "ShotReviewWall", Vector2.zero, Vector2.zero,
                SpatialUiKit.CornerCard, SpatialUiKit.Window, border: true, shadow: false,
                useGlass: true, role: SpatialUiKit.TokenRole.Window);
            var panelRt = (RectTransform)_reviewPanel.transform;
            panelRt.anchorMin = Vector2.zero; panelRt.anchorMax = Vector2.one;
            panelRt.offsetMin = new Vector2(8f, 68f); panelRt.offsetMax = new Vector2(-8f, -8f);
            RuntimeUiFactory.CreateTmpLabel(_reviewPanel.transform, "Title", "回看画面墙", (int)SpatialUiKit.Section,
                new Vector2(-70f, 174f), new Vector2(440f, 38f), SpatialUiKit.TextPrimary, FontStyle.Bold);
            _reviewReceipt = RuntimeUiFactory.CreateTmpLabel(_reviewPanel.transform, "Receipt", "保存镜头后自动生成参考帧",
                (int)SpatialUiKit.Caption, new Vector2(-70f, 140f), new Vector2(480f, 28f), SpatialUiKit.TextSecondary);
            var close = SpatialUiKit.Button(_reviewPanel.transform, "CloseReviewWall", "收起",
                new Vector2(270f, 166f), new Vector2(118f, SpatialUiKit.MinTouchHeight),
                SpatialUiKit.Emphasis.Ghost, () => SetReviewMode(false));
            var closeLbl = close.GetComponentInChildren<TMP_Text>();
            if (closeLbl != null) closeLbl.fontSize = SpatialUiKit.Subtitle;

            var viewport = SpatialUiKit.Surface(_reviewPanel.transform, "Viewport", Vector2.zero, Vector2.zero,
                SpatialUiKit.CornerControl, SpatialUiKit.Card, border: true, shadow: false,
                useGlass: false, role: SpatialUiKit.TokenRole.Card);
            var vpRt = (RectTransform)viewport.transform;
            vpRt.anchorMin = Vector2.zero; vpRt.anchorMax = Vector2.one;
            vpRt.offsetMin = new Vector2(16f, 16f); vpRt.offsetMax = new Vector2(-16f, -104f);
            viewport.AddComponent<Mask>().showMaskGraphic = false;
            _reviewScroll = viewport.AddComponent<ScrollRect>();
            _reviewScroll.horizontal = false;
            _reviewScroll.vertical = true;
            _reviewScroll.scrollSensitivity = 24f;
            _reviewScroll.viewport = (RectTransform)viewport.transform;

            var content = new GameObject("Shots", typeof(RectTransform));
            content.transform.SetParent(viewport.transform, false);
            _reviewContent = (RectTransform)content.transform;
            _reviewContent.anchorMin = new Vector2(0f, 1f);
            _reviewContent.anchorMax = new Vector2(1f, 1f);
            _reviewContent.pivot = new Vector2(0.5f, 1f);
            _reviewContent.sizeDelta = Vector2.zero;
            var grid = content.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(204f, 160f);
            grid.spacing = new Vector2(10f, 10f);
            grid.padding = new RectOffset(6, 6, 6, 6);
            grid.startCorner = GridLayoutGroup.Corner.UpperLeft;
            grid.startAxis = GridLayoutGroup.Axis.Horizontal;
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 3;
            grid.childAlignment = TextAnchor.UpperCenter;
            content.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            _reviewScroll.content = _reviewContent;

            _reviewEmpty = RuntimeUiFactory.CreateTmpLabel(_reviewPanel.transform, "Empty", "保存镜头后，这里会出现真实参考帧",
                (int)SpatialUiKit.Subtitle, new Vector2(0f, -14f), new Vector2(540f, 80f), SpatialUiKit.TextSecondary);
            BuildShotPreview(_reviewPanel.transform);
            _reviewPanel.SetActive(false);
        }

        private void SetReviewMode(bool open)
        {
            if (_reviewPanel == null) return;
            CloseShotPreview();
            _reviewPanel.SetActive(open);
            if (open) RefreshReviewWall();
        }

        private void RefreshReviewWall()
        {
            if (_reviewContent == null) return;
            if (_workbench == null) _workbench = FindAnyObjectByType<SpatialWorkbench>();
            foreach (var tile in _reviewTiles)
                if (tile != null)
                {
                    tile.SetActive(false);
                    if (Application.isPlaying) Destroy(tile);
                    else DestroyImmediate(tile);
                }
            _reviewTiles.Clear();
            int count = 0;
            if (_workbench?.library != null)
            {
                foreach (var shot in _workbench.library.Shots)
                {
                    if (shot == null || shot.savedRevision < 1) continue;
                    CreateReviewTile(shot);
                    count++;
                }
            }
            _reviewEmpty.gameObject.SetActive(count == 0);
            _reviewEmpty.text = count == 0 ? "保存镜头后，这里会出现真实参考帧" : "";
            Canvas.ForceUpdateCanvases();
            if (_reviewScroll != null) _reviewScroll.verticalNormalizedPosition = 0f;
        }

        private void CreateReviewTile(ShotData shot)
        {
            var frame = _workbench.GetReferenceFrame(shot);
            var tile = SpatialUiKit.Button(_reviewContent, "Shot_" + shot.shotId,
                $"镜头 {shot.shotId} · 第{shot.savedRevision}版", Vector2.zero,
                new Vector2(204f, 160f), SpatialUiKit.Emphasis.Secondary, () => OpenShotPreview(shot));
            bool selected = shot == _workbench.SelectedShot;
            SpatialUiKit.SetSurfaceColor(tile.GetComponent<Image>(),
                selected ? SpatialUiKit.SelectedFill : SpatialUiKit.Control,
                selected ? SpatialUiKit.TokenRole.SelectedFill : SpatialUiKit.TokenRole.Control);
            var label = tile.GetComponentInChildren<TMP_Text>();
            label.fontSize = SpatialUiKit.Caption;
            label.color = selected ? SpatialUiKit.SelectedAccent : SpatialUiKit.TextPrimary;
            label.rectTransform.anchorMin = new Vector2(0f, 0f);
            label.rectTransform.anchorMax = new Vector2(1f, 0f);
            label.rectTransform.sizeDelta = new Vector2(-8f, 32f);
            label.rectTransform.anchoredPosition = new Vector2(0f, 18f);

            var imageGo = new GameObject("ReferenceFrame", typeof(RectTransform), typeof(RawImage));
            imageGo.transform.SetParent(tile.transform, false);
            imageGo.transform.SetAsFirstSibling();
            var image = imageGo.GetComponent<RawImage>();
            image.raycastTarget = false;
            image.texture = frame;
            image.color = frame != null ? Color.white : SpatialUiKit.Card;
            float aspect = frame != null ? (float)frame.width / frame.height : ShotCameraState.NormalizeAspect(shot.camera.aspect);
            var size = aspect >= 1f
                ? new Vector2(188f, 188f / aspect)
                : new Vector2(108f * aspect, 108f);
            image.rectTransform.sizeDelta = size;
            image.rectTransform.anchoredPosition = new Vector2(0f, 22f + (108f - size.y) * 0.5f);
            if (frame == null)
                RuntimeUiFactory.CreateTmpLabel(imageGo.transform, "Missing", "暂无参考帧", (int)SpatialUiKit.Caption,
                    Vector2.zero, new Vector2(176f, 34f), SpatialUiKit.TextSecondary);
            _reviewTiles.Add(tile.gameObject);
        }
    }
}
