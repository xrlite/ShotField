// Sp01PointerInput 的空间指针落点 API（partial）。
//
// 空间通道给的是「命中的对象 + 世界坐标」，不是屏幕坐标，所以不能复用屏幕射线那条路；
// 这里直接把命中对象交给状态机，再按世界坐标拖动，落盘仍走原来的 Drop()。

using UnityEngine;

namespace ShotField.SP01
{
    public sealed partial class Sp01PointerInput
    {
        public Sp01Piece Dragging => m_Dragging;

        /// <summary>按「命中的 GameObject」开始选中；成功返回 true。</summary>
        public bool BeginAt(GameObject hitObject)
        {
            if (m_Dragging != null) return false;

            var piece = hitObject != null ? hitObject.GetComponentInParent<Sp01Piece>() : null;
            if (piece == null) return false;

            m_Dragging = piece;
            piece.SetSelected(true);
            m_Plane = new Plane(Vector3.up, piece.transform.position);
            m_GrabOffset = Vector3.zero;
            Debug.Log($"[SP01] select id={piece.pieceId} via=spatial");
            return true;
        }

        /// <summary>按世界坐标移动当前选中的物件（父级缩放由 transform.position 自动换算）。</summary>
        public void MoveToWorld(Vector3 world)
        {
            if (m_Dragging == null) return;
            m_Dragging.transform.position = world;
        }

        /// <summary>结束拖动并落盘，复用鼠标/触摸同一条 Drop。</summary>
        public void EndDrag()
        {
            if (m_Dragging == null) return;
            Drop();
        }
    }
}
