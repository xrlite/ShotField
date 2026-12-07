using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ShotField.RuntimeUI
{
    public sealed partial class TimelineCardView
    {
        private float _timeOffset;
        private RectTransform _timeStrip;
        private TMPro.TMP_Text _visibleRange;
        private Button _previousTimePage;
        private Button _nextTimePage;

        private float StripWidth => TrackWidth * _timeZoom;
        private float VisibleTimeFraction => 1f / _timeZoom;

        private RectTransform BuildTimelineViewport(Transform root)
        {
            var viewport = new GameObject("TimeViewport", typeof(RectTransform), typeof(RectMask2D));
            viewport.transform.SetParent(root, false);
            var rect = (RectTransform)viewport.transform;
            rect.sizeDelta = new Vector2(TrackWidth, 380f);
            rect.anchoredPosition = new Vector2(TrackCenter, -8f);

            var content = new GameObject("TimeStrip", typeof(RectTransform));
            content.transform.SetParent(rect, false);
            _timeStrip = (RectTransform)content.transform;
            _timeStrip.sizeDelta = new Vector2(StripWidth, 380f);
            return _timeStrip;
        }

        private void BuildTimeNavigation(Transform root)
        {
            if (_timeZoom > 1f)
            {
                float navY = BottomNoteY + 46f;
                _previousTimePage = SpatialUiKit.Button(root, "PreviousTimePage", "往前",
                    new Vector2(TrackCenter - TrackWidth * 0.5f + 60f, navY),
                    new Vector2(120f, SpatialUiKit.MinTouchHeight), SpatialUiKit.Emphasis.Secondary, () => PageTime(-1f));
                _nextTimePage = SpatialUiKit.Button(root, "NextTimePage", "往后",
                    new Vector2(TrackCenter + TrackWidth * 0.5f - 60f, navY),
                    new Vector2(120f, SpatialUiKit.MinTouchHeight), SpatialUiKit.Emphasis.Secondary, () => PageTime(1f));
                _visibleRange = Label(root, "VisibleTimeRange", "", new Vector2(TrackCenter, navY),
                    new Vector2(250f, 32f), (int)SpatialUiKit.Caption, SpatialUiKit.TextSecondary);
            }
            else
            {
                _previousTimePage = null;
                _nextTimePage = null;
                _visibleRange = null;
            }
            PlaceTimeStrip();
        }

        private void PageTime(float direction)
        {
            _timeOffset = Mathf.Clamp(_timeOffset + direction * VisibleTimeFraction * 0.5f, 0f, 1f - VisibleTimeFraction);
            PlaceTimeStrip();
        }

        private void PlaceTimeStrip()
        {
            _timeStrip.anchoredPosition = new Vector2((StripWidth - TrackWidth) * 0.5f - StripWidth * _timeOffset, 4f);
            if (_visibleRange == null) return;
            float total = Model?.TotalDuration ?? 60f;
            _visibleRange.text = $"{_timeOffset * total:0.#} – {(_timeOffset + VisibleTimeFraction) * total:0.#} 秒";
            _previousTimePage.interactable = _timeOffset > 0.0001f;
            _nextTimePage.interactable = _timeOffset + VisibleTimeFraction < 0.9999f;
        }

        private void AddRulerInput(Transform parent)
        {
            var ruler = Panel(parent, "SeekRuler", new Vector2(0f, 160f), new Vector2(StripWidth, 44f), Color.clear);
            var input = ruler.gameObject.AddComponent<EventTrigger>();
            var click = new EventTrigger.Entry { eventID = EventTriggerType.PointerClick };
            click.callback.AddListener(data =>
            {
                if (data is not PointerEventData pointer || _timeline == null ||
                    !RectTransformUtility.ScreenPointToLocalPointInRectangle(ruler, pointer.position, ResolveCamera(pointer), out Vector2 local))
                    return;
                _timeline.SeekNormalized(Mathf.Clamp01(local.x / StripWidth + 0.5f));
            });
            input.triggers.Add(click);
        }

        private void OnTimeUpdated(float value) { NormalizedTime = Mathf.Clamp01(value); RefreshPlayhead(); }
        private void RefreshPlayhead()
        {
            if (_playhead == null) return;
            int trackGaps = Mathf.Max(0, ActiveTrackCount - 1);
            _playhead.rectTransform.anchoredPosition = new Vector2(
                StripWidth * (NormalizedTime - 0.5f), TrackTop - TrackPitch * trackGaps * 0.5f);
        }

        public int GetDropIndex(int from, PointerEventData data)
        {
            if (_track == null || data == null || !RectTransformUtility.ScreenPointToLocalPointInRectangle(_track, data.position, ResolveCamera(data), out Vector2 point)) return from;
            int nearest = from; float distance = float.MaxValue;
            for (int i = 0; i < _clipRects.Count; i++)
            {
                if (_clipRects[i] == null) continue;
                float d = Mathf.Abs(_clipRects[i].anchoredPosition.x - point.x);
                if (d < distance) { distance = d; nearest = i; }
            }
            return nearest;
        }

        public float GetTrimDuration(int index, float originalDuration, PointerEventData data)
        {
            if (_track == null || data == null || index < 0 || index >= _clipRects.Count) return originalDuration;
            var camera = ResolveCamera(data);
            if (_clipRects[index] == null ||
                !RectTransformUtility.ScreenPointToLocalPointInRectangle(_track, data.position, camera, out Vector2 point) ||
                !RectTransformUtility.ScreenPointToLocalPointInRectangle(_track, data.pressPosition, camera, out Vector2 press))
                return originalDuration;
            float scale = Model != null && Model.TotalDuration > 0.001f ? StripWidth / Model.TotalDuration : 1f;
            return Mathf.Max(0.1f, originalDuration + (point.x - press.x) / Mathf.Max(0.001f, scale));
        }

        private Camera ResolveCamera(PointerEventData data) =>
            data.pressEventCamera ?? _card?.Canvas?.worldCamera ?? Camera.main;

    }
}
