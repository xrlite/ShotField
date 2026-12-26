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
        int m_BlankTapSerial;
        public int BlankTapSerial => m_BlankTapSerial;
        public void NotifyBlankTap() => m_BlankTapSerial++;

        static bool IsSandboxMode() => Sp01Root.Instance == null || !Sp01Root.Instance.IsOneToOne;

        static bool ShouldRouteGroundToWalk(Sp01Piece piece) =>
            piece != null && IsSandboxMode() && Sp01ActorWalk.IsGroundPiece(piece) && Sp01ActorWalk.SelectedActorPiece() != null;

        /// <summary>射线点中可行走地面（含 "ground" Sp01Piece）：水面 → 波纹；沙盘模式下选中演员时点地面/台面 → 立即走位。</summary>
        bool TryWorldTap(Ray ray)
        {
            var hits = Physics.RaycastAll(ray, maxRayDistance, ~0, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            for (int i = 0; i < hits.Length; i++)
            {
                var col = hits[i].collider;
                if (col == null || col.gameObject.layer == 5) continue;
                if (V5.V5WaterSurface.HandleTap(col, hits[i].point)) return true;
                if (!Sp01ActorWalk.IsWalkableGroundCollider(col))
                {
                    if (IsSeeThrough(col)) continue;
                    return false;
                }
                if (!IsSandboxMode() || Sp01ActorWalk.SelectedActorPiece() == null) return false;
                bool ok = Sp01ActorWalk.TryMoveSelectedTo(hits[i].point, out var note);
                if (!string.IsNullOrEmpty(note)) NotifyFeedback(note);
                return ok || !string.IsNullOrEmpty(note);
            }
            return false;
        }

        /// <summary>空间通道命中非激活物件或可行走地面（水面/地面）时走波纹与点哪走哪。</summary>
        public bool HandleWorldHit(GameObject hit, Vector3 worldPoint)
        {
            var col = hit != null ? hit.GetComponentInParent<Collider>() : null;
            if (col != null && V5.V5WaterSurface.HandleTap(col, worldPoint)) return true;
            if (!IsSandboxMode()) return false;
            if (Sp01ActorWalk.SelectedActorPiece() == null) return false;
            if (col == null || !Sp01ActorWalk.IsWalkableGroundCollider(col)) return false;
            worldPoint = ProjectPointOntoCollider(col, worldPoint);
            bool ok = Sp01ActorWalk.TryMoveSelectedTo(worldPoint, out var note);
            if (!string.IsNullOrEmpty(note)) NotifyFeedback(note);
            return ok;
        }

        static Vector3 ProjectPointOntoCollider(Collider col, Vector3 worldPoint)
        {
            if (col == null) return worldPoint;
            var b = col.bounds;
            var ray = new Ray(new Vector3(worldPoint.x, b.max.y + 0.5f, worldPoint.z), Vector3.down);
            if (col.Raycast(ray, out var hitInfo, b.size.y + 1f)) return hitInfo.point;
            return new Vector3(worldPoint.x, b.max.y, worldPoint.z);
        }

        const string TablePath = "Stage/SP01Root/SP01Static/Tabletop";
        const float TableMargin = 0.03f;

        BoxCollider m_Table;
        bool m_TableResolved;
        float m_SpatialY;
        Vector3 m_SpatialStartLocalPosition;
        PropPose m_DragStartPose;
        float m_LastClampFeedbackTime = -10f;

        static bool IsCommandId(string id) =>
            !string.IsNullOrEmpty(id) && (id.StartsWith("ACT_") || id.StartsWith("TRK_") || id.StartsWith("WIN_"));

        /// <summary>
        /// 沿射线找第一个可点选目标；透明件（橱窗玻璃、贴花）不拦点击——用户看得见就该点得到。
        /// 2026-12-13 实测：主演站在店铺橱窗内，射线先打到 WindowPane（alpha 0.08 的玻璃），
        /// 而它没有 Sp01Piece，单次 Raycast 直接判空 → 橱窗后的演员完全点不到（关键输入失效）。
        /// 实心遮挡（墙、柜体）仍然拦截：点到墙不该选中墙后的东西。
        /// </summary>
        public static Sp01Piece PickThroughGlass(Ray ray, float maxDistance)
        {
            return PickThroughGlass(ray, maxDistance, out _);
        }

        /// <summary>同上，并带回命中点：进度轨这类「点哪到哪」的热区要靠它算位置。</summary>
        public static Sp01Piece PickThroughGlass(Ray ray, float maxDistance, out Vector3 point)
        {
            point = Vector3.zero;
            var hits = Physics.RaycastAll(ray, maxDistance, ~0, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            for (int i = 0; i < hits.Length; i++)
            {
                var piece = hits[i].collider.GetComponentInParent<Sp01Piece>();
                if (piece != null)
                {
                    if (ShouldRouteGroundToWalk(piece)) return null;
                    point = hits[i].point;
                    return piece;
                }
                if (!IsSeeThrough(hits[i].collider)) return null;
            }
            return null;
        }

        /// <summary>透明件判定：进透明队列（≥2500）或底色 alpha 明显小于 1。</summary>
        static bool IsSeeThrough(Collider c)
        {
            var mr = c.GetComponent<MeshRenderer>();
            var m = mr != null ? mr.sharedMaterial : null;
            if (m == null) return false;
            if (m.renderQueue >= 2500) return true;
            if (m.HasProperty("_BaseColor") && m.GetColor("_BaseColor").a < 0.5f) return true;
            if (m.HasProperty("_Color") && m.GetColor("_Color").a < 0.5f) return true;
            return false;
        }

        // 素材库按下待定：移动超过阈值才算「拖出」，否则松手仍按「点一下添加」。
        Sp01Piece m_PendingLibrary;
        Vector2 m_PendingScreen;

        void BeginLibraryPending(Sp01Piece piece, Vector2 screen)
        {
            m_PendingLibrary = piece;
            m_PendingScreen = screen;
        }

        /// <summary>按住素材库条目后移动：超阈值就在指针处生成预览件并转入拖动。返回是否已接管。</summary>
        bool LibraryDrag(Vector2 screen)
        {
            if (Vector2.Distance(screen, m_PendingScreen) < 14f) return true;   // 还没拖出去，继续等
            var panel = FindAnyObjectByType<Sp01AssetPanel>();
            var item = panel != null ? panel.SpawnForDrag(m_PendingLibrary.pieceId, screen) : null;
            m_PendingLibrary = null;
            if (item == null) return true;
            m_Dragging = item;
            m_HasMoved = true;
            item.SetSelected(true);
            CaptureDragStart(item);
            m_Plane = new Plane(Vector3.up, item.transform.position);
            m_GrabOffset = Vector3.zero;
            return true;
        }

        /// <summary>没拖出去就松手：按「点一下添加」处理（走既有命令链）。</summary>
        void LibraryDrop()
        {
            var pending = m_PendingLibrary;
            m_PendingLibrary = null;
            m_ActiveFinger = -1;
            if (pending != null) FindAnyObjectByType<Sp01SpatialChannel>()?.HandleActionTap(pending.pieceId);
        }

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
                if (placed.pieceId.StartsWith("atoll.") && V5.V5StudioShellBridge.Instance is { } shell)
                {
                    var tr = placed.transform;
                    var start = tr.parent.InverseTransformPoint(m_DragStartPose.position);
                    var rot = Quaternion.Inverse(tr.parent.rotation) * m_DragStartPose.rotation;
                    shell.PushUndo(placed.pieceId, () => { if (tr) tr.SetLocalPositionAndRotation(start, rot); });
                    return;
                }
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
            if (ShouldRouteGroundToWalk(piece)) return false;

            m_Dragging = piece;
            m_HasMoved = false;
            piece.SetSelected(true);
            // 机位机身：记下拖动起点，松手时按它把位移写回轨迹。
            piece.GetComponent<Sp01CamBody>()?.NoteDragStart();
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
            NoteMove(world);
            ApplyClampedWorld(world);
        }

        /// <summary>位移超过 5 mm 才算「拖过」；低于它按手抖处理，仍归为纯点选。</summary>
        void NoteMove(Vector3 world)
        {
            if (m_HasMoved || m_Dragging == null) return;
            if ((world - m_Dragging.transform.position).sqrMagnitude > 2.5e-5f) m_HasMoved = true;
        }

        void ApplyClampedWorld(Vector3 world)
        {
            if (m_Dragging == null) return;
            if (V5.V5AtollJellyCase.Instance is { } island)
            {
                var piece = m_Dragging;
                if (Harness.HarnessState.IsHostEntityLocked(piece.pieceId)) return;
                if (piece.pieceId.StartsWith("user.actor."))
                {
                    piece.transform.localPosition = island.WalkPoint(piece.transform.parent.InverseTransformPoint(world));
                    return;
                }
                if (piece.pieceId.StartsWith("atoll."))
                {
                    island.Life.Hold(piece.transform);
                    var at = piece.transform.parent.InverseTransformPoint(world);
                    piece.transform.localPosition = new Vector3(Mathf.Clamp(at.x,-.65f,.65f), at.y, Mathf.Clamp(at.z,-.65f,.65f));
                    return;
                }
            }
            if (!m_TableResolved) ResolveTable();

            // 桌面包围盒必须真的有效才夹持。2026-12-13 实测：SP01Static/Tabletop 在本场景是退化盒
            // （bounds.extents 全 0），min > max 会让 Mathf.Clamp 把物件吸到对角 —— 纯点选一次就把演员
            // 吸走 0.06 m 并写盘，用户以为只是"点了一下"。退化时按不夹持处理，物件留在原位。
            if (m_Table != null)
            {
                var b = m_Table.bounds;
                float minX = b.min.x + TableMargin, maxX = b.max.x - TableMargin;
                float minZ = b.min.z + TableMargin, maxZ = b.max.z - TableMargin;
                if (maxX > minX && maxZ > minZ)
                {
                    float clampedX = Mathf.Clamp(world.x, minX, maxX);
                    float clampedZ = Mathf.Clamp(world.z, minZ, maxZ);
                    bool clamped = Mathf.Abs(clampedX - world.x) > 1e-4f || Mathf.Abs(clampedZ - world.z) > 1e-4f;
                    world.x = clampedX;
                    world.z = clampedZ;
                    if (clamped && Time.unscaledTime - m_LastClampFeedbackTime > 0.75f)
                    {
                        m_LastClampFeedbackTime = Time.unscaledTime;
                        NotifyFeedback("已贴合桌沿边界");
                    }
                }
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
            if (go != null && go.activeInHierarchy) { m_Table = go.GetComponent<BoxCollider>(); return; }
            var deck = GameObject.Find("Stage/ProjectPreview/Deck");
            if (deck != null) m_Table = deck.GetComponent<BoxCollider>();
        }
    }
}
