using UnityEngine;
using UnityEngine.EventSystems;

namespace ShotField.RuntimeUI
{
    /// <summary>镜头 Clip 的指针拖动适配器；排序完全委托给 TimelineCardView。</summary>
    public sealed class TimelineClipDrag : MonoBehaviour, IPointerDownHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        private TimelineCardView _view;
        private int _index;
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
            if (!CanDrag(eventData)) return;
            _dragPointerId = eventData.pointerId;
            _dragging = true;
        }

        // 拖动中保留片段位置，松手时按落点排序。
        public void OnDrag(PointerEventData eventData) { }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (!_dragging || eventData.pointerId != _dragPointerId) return;
            _dragging = false;
            _view.ReorderClip(_index, _view.GetDropIndex(_index, eventData));
        }

        private bool CanDrag(PointerEventData eventData)
        {
            if (_view == null || eventData == null || eventData.pointerPress != gameObject) return false;
            if (EventSystem.current == null)
            {
                if (Application.isPlaying) Debug.LogWarning("[TimelineCardView] Drag unavailable: EventSystem missing", this);
                return false;
            }
            return true;
        }

        private void OnDisable() => _dragging = false;
    }
}
