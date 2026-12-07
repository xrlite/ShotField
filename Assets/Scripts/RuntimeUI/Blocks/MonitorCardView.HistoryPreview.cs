using System;
using ShotField.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ShotField.RuntimeUI
{
    public sealed partial class MonitorCardView
    {
        private GameObject _shotPreview;
        private RawImage _historicalFrame;
        private AspectRatioFitter _historicalAspect;
        private TMP_Text _historicalNote;

        private void BuildShotPreview(Transform parent)
        {
            _shotPreview = SpatialUiKit.Surface(parent, "SavedShotPreview", Vector2.zero, Vector2.zero,
                SpatialUiKit.CornerCard, SpatialUiKit.Card, border: true, shadow: false,
                useGlass: true, role: SpatialUiKit.TokenRole.Card);
            var panel = (RectTransform)_shotPreview.transform;
            panel.anchorMin = Vector2.zero;
            panel.anchorMax = Vector2.one;
            panel.offsetMin = new Vector2(16f, 16f);
            panel.offsetMax = new Vector2(-16f, -104f);

            var header = SpatialUiKit.Button(panel, "BackToShotWall", "返回镜头列表",
                Vector2.zero, new Vector2(176f, SpatialUiKit.MinTouchHeight),
                SpatialUiKit.Emphasis.Secondary, CloseShotPreview);
            var headerRt = header.GetComponent<RectTransform>();
            headerRt.anchorMin = new Vector2(0f, 1f);
            headerRt.anchorMax = new Vector2(0f, 1f);
            headerRt.anchoredPosition = new Vector2(96f, -32f);
            var hdrLbl = header.GetComponentInChildren<TMP_Text>();
            if (hdrLbl != null) hdrLbl.fontSize = SpatialUiKit.Caption;

            _historicalNote = RuntimeUiFactory.CreateTmpLabel(panel, "HistoricalShotNote", "",
                (int)SpatialUiKit.Subtitle, Vector2.zero, Vector2.zero, SpatialUiKit.TextPrimary);
            var note = _historicalNote.rectTransform;
            note.anchorMin = new Vector2(0f, 1f);
            note.anchorMax = Vector2.one;
            note.offsetMin = new Vector2(198f, -58f);
            note.offsetMax = new Vector2(-8f, -4f);
            _historicalNote.alignment = TextAlignmentOptions.MidlineLeft;

            var viewport = new GameObject("HistoricalFrameViewport", typeof(RectTransform));
            viewport.transform.SetParent(panel, false);
            var rect = (RectTransform)viewport.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(8f, 8f);
            rect.offsetMax = new Vector2(-8f, -66f);
            var child = new GameObject("HistoricalFrame", typeof(RectTransform), typeof(RawImage), typeof(AspectRatioFitter));
            child.transform.SetParent(rect, false);
            _historicalFrame = child.GetComponent<RawImage>();
            _historicalFrame.raycastTarget = false;
            _historicalAspect = child.GetComponent<AspectRatioFitter>();
            _historicalAspect.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            _shotPreview.SetActive(false);
        }

        private void OpenShotPreview(ShotData shot)
        {
            _reviewScroll.gameObject.SetActive(false);
            _reviewEmpty.gameObject.SetActive(false);
            _shotPreview.SetActive(true);
            _historicalFrame.gameObject.SetActive(false);
            _historicalFrame.texture = null;
            try
            {
                var texture = _workbench.LoadReviewFrame(shot);
                if (texture == null) throw new InvalidOperationException("镜头参考帧暂不可用。");
                _historicalFrame.texture = texture;
                _historicalAspect.aspectRatio = (float)texture.width / texture.height;
                _historicalFrame.gameObject.SetActive(true);
                string stage = shot.stage?.IsValid == true ? shot.stage.Id : "旧镜头 · 舞台未记录";
                _historicalNote.text = $"{shot.shotId} · 第{shot.savedRevision}版 · {stage}";
            }
            catch (Exception ex)
            {
                _historicalNote.text = ex is InvalidOperationException ? ex.Message : "镜头参考帧暂不可用。";
                Debug.LogWarning("[ReviewWall] " + ex.Message);
            }
        }

        private void CloseShotPreview()
        {
            if (_shotPreview == null) return;
            _historicalFrame.texture = null;
            _shotPreview.SetActive(false);
            _reviewScroll.gameObject.SetActive(true);
        }
    }
}
