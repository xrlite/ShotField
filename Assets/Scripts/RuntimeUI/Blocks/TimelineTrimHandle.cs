using UnityEngine;
using UnityEngine.EventSystems;

namespace ShotField.RuntimeUI
{
    /// <summary>Clip 右缘手柄：把指针位移换算为时长，松手提交真实裁切。</summary>
    public sealed class TimelineTrimHandle : MonoBehaviour, IPointerDownHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        private TimelineCardView _view;
        private int _index;
        private float _originalDuration;
        private bool _dragging;
        private int _dragPointerId;

        public void Bind(TimelineCardView view, int index)
        {
            _view = view;
            _index = index;
        }

        // 接收按下，让 EventSystem 把这次拖动归给握住的片段或裁切柄。
        public void OnPointerDown(PointerEventData eventData) { }

        public void OnBeginDrag(PointerEventData eventData)
        {
            _dragging = false;
            if (!CanTrim(eventData) || _view.Model?.clips == null || _index < 0 || _index >= _view.ClipCount) return;
            _originalDuration = _view.Model.clips[_index].durationSeconds;
            _dragPointerId = eventData.pointerId;
            _dragging = true;
        }

        // 松手时统一提交时长，拖动期间保留现有轨道布局。
        public void OnDrag(PointerEventData eventData) { }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (!_dragging || eventData.pointerId != _dragPointerId) return;
            _dragging = false;
            _view.TrimClip(_index, _view.GetTrimDuration(_index, _originalDuration, eventData));
        }

        private bool CanTrim(PointerEventData eventData)
        {
            if (_view == null || eventData == null || eventData.pointerPress != gameObject) return false;
            if (EventSystem.current == null)
            {
                if (Application.isPlaying) Debug.LogWarning("[TimelineCardView] Trim unavailable: EventSystem missing", this);
                return false;
            }
            return true;
        }

        private void OnDisable() => _dragging = false;
    }
}
