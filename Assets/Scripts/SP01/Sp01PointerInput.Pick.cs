// Sp01PointerInput 的空间指针落点 API（partial）。
//
// 空间通道给的是「命中的对象 + 世界坐标」，不是屏幕坐标，所以不能复用屏幕射线那条路；
// 这里直接把命中对象交给状态机，再按世界坐标拖动，落盘仍走原来的 Drop()。
//
// 与鼠标通道保持同一口径：
//   · 拖动只改水平位置，高度保持物件原来的高度（空间指针的 Y 不代表桌面高度）。
//   · 写入本地坐标（落盘存的就是本地坐标），避免父级缩放一换就错位。
//   · 水平位置夹在桌面范围内，物件不会被拖出台面。

using ShotField.Core;
using ShotField.RuntimeUI;
using UnityEngine;

namespace ShotField.SP01
{
    public sealed partial class Sp01PointerInput
    {
        public Sp01Piece Dragging => m_Dragging;

        const string TablePath = "Stage/SP01Root/SP01Static/Tabletop";
        const float TableMargin = 0.03f;

        BoxCollider m_Table;
        bool m_TableResolved;
        float m_SpatialY;
        Vector3 m_SpatialStartLocalPosition;
        PropPose m_DragStartPose;

        static bool IsCommandId(string id) =>
            !string.IsNullOrEmpty(id) && (id.StartsWith("ACT_") || id.StartsWith("TRK_") || id.StartsWith("WIN_"));

        void CaptureDragStart(Sp01Piece piece)
        {
            if (piece == null) return;
            var reg = Sp01EntityRegistry.Resolve(piece.pieceId);
            string id = reg != null ? reg.id : piece.pieceId;
            m_DragStartPose = new PropPose(id, piece.transform.position, piece.transform.rotation);
        }

        void RecordDragUndo(Sp01Piece placed)
        {
            if (placed == null || string.IsNullOrEmpty(m_DragStartPose.propId)) return;
            var after = new PropPose(m_DragStartPose.propId, placed.transform.position, placed.transform.rotation);
            var rec = new PropMoveRecord(m_DragStartPose, after);
            if (rec.IsMeaningful(0.001f))
            {
                ScenePropGrab.History.Push(rec);
                EditHistory.Push(EditKind.Prop);
            }
        }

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
            m_SpatialY = piece.transform.position.y;
            m_SpatialStartLocalPosition = piece.transform.localPosition;
            CaptureDragStart(piece);
            NotifyFeedback($"已选中：{piece.pieceId}");
            Debug.Log($"[SP01] select id={piece.pieceId} via=spatial");
            return true;
        }

        /// <summary>按世界坐标移动当前选中的物件：只取水平分量，夹在桌面内，写本地坐标。</summary>
        public void MoveToWorld(Vector3 world)
        {
            if (m_Dragging == null) return;
            world.y = m_SpatialY;
            ApplyClampedWorld(world);
        }

        void ApplyClampedWorld(Vector3 world)
        {
            if (m_Dragging == null) return;
            if (!m_TableResolved) ResolveTable();

            if (m_Table != null)
            {
                var b = m_Table.bounds;
                world.x = Mathf.Clamp(world.x, b.min.x + TableMargin, b.max.x - TableMargin);
                world.z = Mathf.Clamp(world.z, b.min.z + TableMargin, b.max.z - TableMargin);
            }

            var parent = m_Dragging.transform.parent;
            m_Dragging.transform.localPosition = parent != null ? parent.InverseTransformPoint(world) : world;
        }

        void NotifyFeedback(string text)
        {
            var ch = FindAnyObjectByType<Sp01SpatialChannel>();
            if (ch != null) ch.FeedbackText = text;
        }

        /// <summary>结束拖动并落盘，复用鼠标/触摸同一条 Drop。</summary>
        public void EndDrag()
        {
            if (m_Dragging == null) return;
            Drop();
        }

        /// <summary>恢复手势开始时的摆位，取消选中，不落盘。</summary>
        public void CancelDrag()
        {
            if (m_Dragging == null) return;
            m_Dragging.transform.localPosition = m_SpatialStartLocalPosition;
            m_Dragging.SetSelected(false);
            m_Dragging = null;
            m_ActiveFinger = -1;
        }

        void ResolveTable()
        {
            m_TableResolved = true;
            var go = GameObject.Find(TablePath);
            if (go == null) return;
            m_Table = go.GetComponent<BoxCollider>();
        }
    }
}
