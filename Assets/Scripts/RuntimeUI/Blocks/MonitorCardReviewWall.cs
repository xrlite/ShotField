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

        private void BuildReviewWall(Transform root)
        {
            RuntimeUiFactory.CreateTmpButton(root, "ReviewWallBtn", "回看墙",
                new Vector2(240f, -164f), new Vector2(108f, 40f), onClick: ToggleReviewWall);
            _reviewPanel = RuntimeUiFactory.CreatePanel(root, "ShotReviewWall",
                new Color(0.075f, 0.085f, 0.105f, 0.99f), new Vector2(0f, 12f), new Vector2(588f, 312f));
            RuntimeUiFactory.CreateTmpLabel(_reviewPanel.transform, "Title", "回看画面墙", 20,
                new Vector2(-70f, 138f), new Vector2(400f, 36f), Color.white, FontStyle.Bold);
            _reviewReceipt = RuntimeUiFactory.CreateTmpLabel(_reviewPanel.transform, "Receipt", "保存镜头后自动生成参考帧", 16,
                new Vector2(-70f, 108f), new Vector2(420f, 24f), new Color(0.87f, 0.82f, 0.72f));
            RuntimeUiFactory.CreateTmpButton(_reviewPanel.transform, "CloseReviewWall", "收起",
                new Vector2(238f, 138f), new Vector2(108f, 40f), onClick: () => SetReviewMode(false));

            var viewport = RuntimeUiFactory.CreatePanel(_reviewPanel.transform, "Viewport",
                new Color(0.05f, 0.06f, 0.08f, 1f), new Vector2(0f, -18f), new Vector2(556f, 212f));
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
            grid.cellSize = new Vector2(176f, 150f);
            grid.spacing = new Vector2(8f, 8f);
            grid.padding = new RectOffset(4, 4, 4, 4);
            grid.startCorner = GridLayoutGroup.Corner.UpperLeft;
            grid.startAxis = GridLayoutGroup.Axis.Horizontal;
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 3;
            grid.childAlignment = TextAnchor.UpperCenter;
            content.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            _reviewScroll.content = _reviewContent;

            _reviewEmpty = RuntimeUiFactory.CreateTmpLabel(_reviewPanel.transform, "Empty", "保存镜头后，这里会出现真实参考帧", 18,
                new Vector2(0f, -8f), new Vector2(520f, 80f), new Color(0.72f, 0.76f, 0.82f));
            _reviewPanel.SetActive(false);
        }

        private void SetReviewMode(bool open)
        {
            if (_reviewPanel == null) return;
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
            var tile = RuntimeUiFactory.CreateTmpButton(_reviewContent, "Shot_" + shot.shotId,
                $"{shot.shotId} · rev{shot.savedRevision:D3}", Vector2.zero,
                new Vector2(176f, 150f), new Color(0.15f, 0.17f, 0.21f, 1f),
                () =>
                {
                    _workbench.SelectShot(shot);
                    SetReviewMode(false);
                });
            tile.GetComponent<Image>().color = shot == _workbench.SelectedShot
                ? new Color(0.79f, 0.66f, 0.38f, 1f)
                : new Color(0.15f, 0.17f, 0.21f, 1f);
            var label = tile.GetComponentInChildren<TMP_Text>();
            label.fontSize = 16;
            label.rectTransform.anchorMin = new Vector2(0f, 0f);
            label.rectTransform.anchorMax = new Vector2(1f, 0f);
            label.rectTransform.sizeDelta = new Vector2(0f, 30f);
            label.rectTransform.anchoredPosition = new Vector2(0f, 15f);

            var imageGo = new GameObject("ReferenceFrame", typeof(RectTransform), typeof(RawImage));
            imageGo.transform.SetParent(tile.transform, false);
            imageGo.transform.SetAsFirstSibling();
            var image = imageGo.GetComponent<RawImage>();
            image.raycastTarget = false;
            image.texture = frame;
            image.color = frame != null ? Color.white : new Color(0.09f, 0.10f, 0.13f, 1f);
            float aspect = frame != null ? (float)frame.width / frame.height : ShotCameraState.NormalizeAspect(shot.camera.aspect);
            var size = aspect >= 1f
                ? new Vector2(168f, 168f / aspect)
                : new Vector2(104f * aspect, 104f);
            image.rectTransform.sizeDelta = size;
            image.rectTransform.anchoredPosition = new Vector2(0f, 22f + (104f - size.y) * 0.5f);
            if (frame == null)
                RuntimeUiFactory.CreateTmpLabel(imageGo.transform, "Missing", "暂无参考帧", 16,
                    Vector2.zero, new Vector2(160f, 32f), new Color(0.72f, 0.76f, 0.82f));
            _reviewTiles.Add(tile.gameObject);
        }
    }
}
