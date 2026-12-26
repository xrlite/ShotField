// 沙盘「点哪走哪」：选中演员后点地面/台面，演员沿避障折线平滑走到目标点（贴地、步态、动态防撞），
// 并把起点→折线→终点同步进 Sp01Performance 路线与 Sp01CastPath 路径线。
// 边界：只驱动被点击的这位演员自己的位移/朝向/步态，不改镜头、不改项目权威状态；不参与录制期回放推进。

using System;
using System.Collections.Generic;
using UnityEngine;

namespace ShotField.SP01
{
    [DisallowMultipleComponent]
    public sealed partial class Sp01ActorWalk : MonoBehaviour
    {
        sealed class MoveState
        {
            public Transform actor;
            public List<Vector3> waypoints;
            public float[] cumDist;
            public float t, duration, totalDist, walked;
            public Animator anim;
            public bool animResolved;
            public Sp01CastGait gait;
        }

        static Sp01ActorWalk s_Instance;
        readonly Dictionary<Transform, MoveState> m_Moves = new Dictionary<Transform, MoveState>();
        Sp01Performance m_CachedPerf;

        public int ActiveMoves => m_Moves.Count;
        public static Sp01ActorWalk Instance => s_Instance;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => s_Instance = null;

        public static Sp01ActorWalk Ensure()
        {
            if (s_Instance != null) return s_Instance;
            var found = FindAnyObjectByType<Sp01ActorWalk>();
            return s_Instance = found != null ? found : new GameObject("[Sp01ActorWalk]").AddComponent<Sp01ActorWalk>();
        }

        public static bool IsGroundPiece(Sp01Piece p) =>
            p != null && p.GetComponent<Sp01WorldItem>() is { } wi && wi.Source == "ground";

        public static bool IsWalkableGroundCollider(Collider col)
        {
            if (col == null || !col.enabled || !col.gameObject.activeInHierarchy || col.isTrigger || col.gameObject.layer == 5) return false;
            if (col.GetComponentInParent<V5.V5WaterSurface>() != null || col.GetComponentInParent<Sp01CamBody>() != null) return false;
            var piece = col.GetComponentInParent<Sp01Piece>();
            if (piece != null) return IsGroundPiece(piece);
            if (V5.V5AtollJellyCase.Instance is { } atoll)
            {
                for (int i = 0; i < atoll.WalkColliderCount; i++)
                    if (col == atoll.WalkColliderAt(i)) return true;
            }
            return IsWalkableTerrainName(col.gameObject.name);
        }

        public static bool IsActor(Sp01Piece p)
        {
            if (p == null) return false;
            var wi = p.GetComponent<Sp01WorldItem>();
            if (wi != null && wi.Actor) return true;
            return !string.IsNullOrEmpty(p.pieceId) && p.pieceId.StartsWith("user.actor.", StringComparison.Ordinal);
        }

        /// <summary>当前被选中的演员：优先对象上下文，其次 V5 属性卡绑定，再次指针当前件。</summary>
        public static Sp01Piece SelectedActorPiece()
        {
            var ctx = FindAnyObjectByType<Sp01ObjectContext>();
            if (ctx != null && IsActor(ctx.Bound)) return ctx.Bound;
            var shell = V5.V5StudioShellBridge.Instance;
            if (shell != null && IsActor(shell.SelectedPiece)) return shell.SelectedPiece;
            var pointer = FindAnyObjectByType<Sp01PointerInput>();
            return pointer != null && IsActor(pointer.Current) ? pointer.Current : null;
        }

        public static bool TryMoveSelectedTo(Vector3 world, out string note)
        {
            var piece = SelectedActorPiece();
            if (piece == null) { note = ""; return false; }
            return MoveActorTo(piece, world, out note);
        }

        public static bool MoveActorTo(Sp01Piece piece, Vector3 world, out string note)
        {
            note = "";
            if (!IsActor(piece)) { note = "走位：先选中一位演员"; return false; }
            var walk = Ensure();
            var actor = piece.transform;
            var space = actor.parent;
            Vector3 startLocal = actor.localPosition;
            Vector3 goalLocal = space != null ? space.InverseTransformPoint(world) : world;
            var atoll = V5.V5AtollJellyCase.Instance;
            if (atoll != null) goalLocal = atoll.WalkPoint(goalLocal);
            else
            {
                if (TryGetWalkBoxBounds(space, out float x0, out float x1, out float z0, out float z1))
                {
                    goalLocal.x = Mathf.Clamp(goalLocal.x, x0, x1);
                    goalLocal.z = Mathf.Clamp(goalLocal.z, z0, z1);
                }
                goalLocal.y = ProbeGroundLocalY(actor, space, goalLocal, startLocal.y);
            }

            var waypoints = BuildPath(actor, space, startLocal, goalLocal, atoll);
            if (waypoints == null || waypoints.Count < 2) { note = "走位：目标太近或被挡住"; return false; }

            var cum = new float[waypoints.Count];
            float dist = 0f;
            for (int i = 1; i < waypoints.Count; i++)
                cum[i] = dist += Vector2.Distance(new Vector2(waypoints[i - 1].x, waypoints[i - 1].z), new Vector2(waypoints[i].x, waypoints[i].z));
            if (dist < 0.015f) { note = "走位：目标太近或被挡住"; return false; }

            Stop(actor);
            float speed = atoll != null ? 0.082f : 0.22f;
            walk.m_Moves[actor] = new MoveState
            {
                actor = actor, waypoints = waypoints, cumDist = cum,
                duration = Mathf.Clamp(dist / speed, 0.35f, 8f), totalDist = dist
            };

            var perf = walk.ResolvePerf();
            if (perf != null)
            {
                if (perf.lead == null) perf.SetLead(actor);
                perf.SetRoute(actor, waypoints[0], waypoints[waypoints.Count - 1], waypoints);
                Sp01CastPath.Ensure().SaveRoutes();
            }
            note = "走位：" + actor.name + " 出发 · " + dist.ToString("F2") + " m";
            return true;
        }

        public static bool IsMoving(Transform actor) => s_Instance != null && actor != null && s_Instance.m_Moves.ContainsKey(actor);

        public static void Stop(Transform actor)
        {
            if (s_Instance == null || actor == null) return;
            if (s_Instance.m_Moves.TryGetValue(actor, out var st) && st != null)
            {
                if (st.gait != null && st.gait.IsValid) st.gait.Sample(0f);
                st.gait?.Dispose();
                s_Instance.m_Moves.Remove(actor);
            }
        }

        Sp01Performance ResolvePerf() => m_CachedPerf != null ? m_CachedPerf : (m_CachedPerf = FindAnyObjectByType<Sp01Performance>());

        void Update()
        {
            if (m_Moves.Count == 0 || Sp01ToolRail.Recording || Sp01Session.Replaying || Sp01ExportBridge.FilmBusy) return;
            List<Transform> done = null;
            var perf = ResolvePerf();
            foreach (var kv in m_Moves)
            {
                var st = kv.Value;
                if (st.actor == null || st.waypoints == null || st.waypoints.Count < 2) { (done ??= new List<Transform>()).Add(kv.Key); continue; }
                Vector3 prevLocal = st.actor.localPosition;
                st.t += Time.deltaTime / Mathf.Max(0.05f, st.duration);
                float u = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(st.t));
                float targetDist = st.totalDist * u;
                EvalPolyline(st.waypoints, st.cumDist, targetDist, out Vector3 nextLocal, out Vector3 segDir);

                var space = st.actor.parent;
                var atoll = V5.V5AtollJellyCase.Instance;
                nextLocal = atoll != null ? atoll.WalkPoint(nextLocal) : new Vector3(nextLocal.x, ProbeGroundLocalY(st.actor, space, nextLocal, prevLocal.y), nextLocal.z);

                Vector3 deltaLocal = new Vector3(nextLocal.x - prevLocal.x, 0f, nextLocal.z - prevLocal.z);
                if (deltaLocal.sqrMagnitude > 1e-8f && HasDynamicObstacleAhead(st.actor, space, prevLocal, deltaLocal, atoll))
                {
                    (done ??= new List<Transform>()).Add(kv.Key);
                    continue;
                }

                st.actor.localPosition = nextLocal;
                if (segDir.sqrMagnitude > 1e-6f)
                {
                    Vector3 wd = space != null ? space.TransformDirection(segDir.normalized) : segDir.normalized;
                    st.actor.rotation = Quaternion.Slerp(st.actor.rotation, Quaternion.LookRotation(wd, Vector3.up), Mathf.Clamp01(Time.deltaTime * 8f));
                }

                if (st.gait == null && perf != null && perf.gaitClip != null)
                {
                    if (!st.animResolved) { st.anim = st.actor.GetComponentInChildren<Animator>(); st.animResolved = true; }
                    if (st.anim != null && (!perf.gaitClip.isHumanMotion || st.anim.isHuman))
                        st.gait = new Sp01CastGait(st.anim, perf.gaitClip);
                }
                st.walked = targetDist;
                if (st.gait != null && st.gait.IsValid) st.gait.Sample(st.walked);
                if (st.t >= 1f) (done ??= new List<Transform>()).Add(kv.Key);
            }
            if (done != null) for (int i = 0; i < done.Count; i++) Stop(done[i]);
        }

        void OnDestroy()
        {
            foreach (var kv in m_Moves) { if (kv.Value?.gait != null && kv.Value.gait.IsValid) kv.Value.gait.Sample(0f); kv.Value?.gait?.Dispose(); }
            m_Moves.Clear();
            if (s_Instance == this) s_Instance = null;
        }

        static float ScaleY(Transform space) => space != null ? Mathf.Max(0.01f, Mathf.Abs(space.lossyScale.y)) : 1f;
        static float ScaleXZ(Transform space) => space != null ? Mathf.Max(0.01f, Mathf.Abs(space.lossyScale.x), Mathf.Abs(space.lossyScale.z)) : 1f;

        static float ProbeGroundLocalY(Transform actor, Transform space, Vector3 local, float fallbackY)
        {
            float scaleY = ScaleY(space);
            Vector3 pWorld = space != null ? space.TransformPoint(new Vector3(local.x, fallbackY, local.z)) : new Vector3(local.x, fallbackY, local.z);
            var hits = Physics.RaycastAll(pWorld + Vector3.up * (0.18f * scaleY), Vector3.down, 0.65f * scaleY, ~0, QueryTriggerInteraction.Ignore);
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            for (int i = 0; i < hits.Length; i++)
            {
                var col = hits[i].collider;
                if (col == null || col.transform == actor || col.transform.IsChildOf(actor) || !IsWalkableGroundCollider(col)) continue;
                return space != null ? space.InverseTransformPoint(hits[i].point).y : hits[i].point.y;
            }
            return fallbackY;
        }

        static bool HasDynamicObstacleAhead(Transform actor, Transform space, Vector3 fromLocal, Vector3 deltaLocal, V5.V5AtollJellyCase atoll)
        {
            float scaleY = ScaleY(space), scaleXZ = ScaleXZ(space);
            Vector3 origin = (space != null ? space.TransformPoint(fromLocal) : fromLocal) + Vector3.up * (0.045f * scaleY);
            Vector3 worldDelta = space != null ? space.TransformVector(deltaLocal) : deltaLocal;
            float step = worldDelta.magnitude;
            if (step < 1e-5f) return false;
            Vector3 dir = worldDelta / step;
            var hits = Physics.SphereCastAll(origin, 0.020f * scaleXZ, dir, step + 0.022f * scaleXZ, ~0, QueryTriggerInteraction.Ignore);
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            for (int i = 0; i < hits.Length; i++)
            {
                var col = hits[i].collider;
                if (IsIgnoredObstacle(col, actor, atoll, scaleY, actor.position.y, true)) continue;
                Vector3 toCol = col.bounds.center - origin; toCol.y = 0f;
                if (hits[i].distance <= 1e-4f && Vector3.Dot(toCol, dir) <= 0.005f * scaleXZ) continue;
                return true;
            }
            return false;
        }

        static void EvalPolyline(List<Vector3> pts, float[] cum, float dist, out Vector3 pos, out Vector3 dir)
        {
            for (int i = 1; i < pts.Count; i++)
            {
                if (dist <= cum[i] || i == pts.Count - 1)
                {
                    float segT = Mathf.Clamp01((dist - cum[i - 1]) / Mathf.Max(1e-5f, cum[i] - cum[i - 1]));
                    pos = Vector3.Lerp(pts[i - 1], pts[i], segT);
                    dir = pts[i] - pts[i - 1]; dir.y = 0f;
                    return;
                }
            }
            pos = pts[pts.Count - 1];
            dir = pts[pts.Count - 1] - pts[pts.Count - 2]; dir.y = 0f;
        }
    }
}
