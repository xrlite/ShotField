// 沙盘「点哪走哪」：选中演员后点地面/台面，演员平滑走到目标点（自动朝向、步态、贴地、障碍前停住），
// 并把起点→终点同步进 Sp01Performance 路线与 Sp01CastPath 路径线。
// 边界：只驱动被点击的这位演员自己的位移/朝向/步态，不改镜头、不改项目权威状态；不参与录制期回放推进。

using System.Collections.Generic;
using UnityEngine;

namespace ShotField.SP01
{
    [DisallowMultipleComponent]
    public sealed class Sp01ActorWalk : MonoBehaviour
    {
        sealed class MoveState
        {
            public Transform actor;
            public Vector3 startLocal, targetLocal;
            public float t, duration, dist, walked;
            public Sp01CastGait gait;
        }

        static Sp01ActorWalk s_Instance;
        readonly Dictionary<Transform, MoveState> m_Moves = new Dictionary<Transform, MoveState>();
        public int ActiveMoves => m_Moves.Count;
        public static Sp01ActorWalk Instance => s_Instance;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => s_Instance = null;

        public static Sp01ActorWalk Ensure()
        {
            if (s_Instance != null) return s_Instance;
            var found = FindAnyObjectByType<Sp01ActorWalk>();
            if (found == null) found = new GameObject("[Sp01ActorWalk]").AddComponent<Sp01ActorWalk>();
            s_Instance = found;
            return found;
        }

        public static bool IsActor(Sp01Piece p)
        {
            if (p == null) return false;
            var wi = p.GetComponent<Sp01WorldItem>();
            if (wi != null && wi.Actor) return true;
            return !string.IsNullOrEmpty(p.pieceId) && p.pieceId.StartsWith("user.actor.");
        }

        /// <summary>当前被选中的演员：优先对象上下文，其次 V5 属性卡绑定，再次指针当前件。</summary>
        public static Sp01Piece SelectedActorPiece()
        {
            var ctx = FindAnyObjectByType<Sp01ObjectContext>();
            if (ctx != null && IsActor(ctx.Bound)) return ctx.Bound;
            var shell = V5.V5StudioShellBridge.Instance;
            if (shell != null && IsActor(shell.SelectedPiece)) return shell.SelectedPiece;
            var pointer = FindAnyObjectByType<Sp01PointerInput>();
            if (pointer != null && IsActor(pointer.Current)) return pointer.Current;
            return null;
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
            Vector3 local = space != null ? space.InverseTransformPoint(world) : world;
            var atoll = V5.V5AtollJellyCase.Instance;
            if (!atoll) ClampToWalkArea(actor, ref local);
            Vector3 startLocal = actor.localPosition;
            local.y = startLocal.y;
            // 贴地：在落点向下打到地面碰撞体（非 Sp01Piece）时采用该高度。
            Vector3 probe = space != null ? space.TransformPoint(local) : local;
            if (!atoll && Physics.Raycast(probe + Vector3.up * 0.45f, Vector3.down, out var ground, 1.2f, ~0, QueryTriggerInteraction.Ignore)
                && ground.collider.GetComponentInParent<Sp01Piece>() == null
                && !ground.collider.transform.IsChildOf(actor))
            {
                local.y = space != null ? space.InverseTransformPoint(ground.point).y : ground.point.y;
            }
            // 障碍避让：沿起点→目标线段检查其它可选中/道具碰撞体，最早命中前 4.5cm 停住。
            local = atoll ? atoll.WalkPoint(local) : StopBeforeObstacle(actor, startLocal, local);
            float dist = Vector3.Distance(new Vector3(startLocal.x, 0f, startLocal.z), new Vector3(local.x, 0f, local.z));
            if (dist < 0.015f) { note = "走位：目标太近或被挡住"; return false; }
            float speed = atoll ? .082f : .22f;
            float duration = Mathf.Clamp(dist / speed, 0.35f, 6f);
            var state = new MoveState { actor = actor, startLocal = startLocal, targetLocal = local, duration = duration, dist = dist };
            walk.m_Moves[actor] = state;

            // 同步演技路线：起点→终点写入 Sp01Performance，并落盘 cast_routes.json（Sp01CastPath 随即画出路径）。
            var perf = FindAnyObjectByType<Sp01Performance>();
            if (perf != null)
            {
                if (perf.lead == null) perf.SetLead(actor);
                var from = new Vector3(startLocal.x, 0f, startLocal.z);
                var to = new Vector3(local.x, 0f, local.z);
                perf.SetRoute(actor, from, to);
                Sp01CastPath.Ensure().SaveRoutes();
            }
            note = "走位：" + actor.name + " 出发 · " + dist.ToString("F2") + " m";
            return true;
        }

        public static bool IsMoving(Transform actor) => s_Instance != null && actor != null && s_Instance.m_Moves.ContainsKey(actor);
        public static void Stop(Transform actor) { if (s_Instance != null && actor != null) s_Instance.m_Moves.Remove(actor); }

        static void ClampToWalkArea(Transform actor, ref Vector3 local)
        {
            var stage = Sp01Root.Instance != null ? Sp01Root.Instance.Stage : null;
            Transform space = actor.parent;
            var go = GameObject.Find("Stage/ProjectPreview/Deck");
            if (go == null || !go.activeInHierarchy) go = GameObject.Find("Stage/SP01Root/SP01Static/Tabletop");
            var box = go != null ? go.GetComponent<BoxCollider>() : null;
            if (box == null || space == null) return;
            var b = box.bounds;
            if (b.extents.sqrMagnitude < 1e-8f) return;
            Vector3 lo = space.InverseTransformPoint(new Vector3(b.min.x, b.center.y, b.min.z));
            Vector3 hi = space.InverseTransformPoint(new Vector3(b.max.x, b.center.y, b.max.z));
            const float margin = 0.04f;
            float minX = Mathf.Min(lo.x, hi.x) + margin, maxX = Mathf.Max(lo.x, hi.x) - margin;
            float minZ = Mathf.Min(lo.z, hi.z) + margin, maxZ = Mathf.Max(lo.z, hi.z) - margin;
            if (maxX > minX) local.x = Mathf.Clamp(local.x, minX, maxX);
            if (maxZ > minZ) local.z = Mathf.Clamp(local.z, minZ, maxZ);
        }

        static Vector3 StopBeforeObstacle(Transform actor, Vector3 from, Vector3 to)
        {
            Vector3 a = new Vector3(from.x, 0f, from.z);
            Vector3 b = new Vector3(to.x, 0f, to.z);
            Vector3 d = b - a;
            float len = d.magnitude;
            if (len < 1e-4f) return to;
            Vector3 dir = d / len;
            float best = 1f;
            var pieces = FindObjectsByType<Sp01Piece>(FindObjectsInactive.Exclude);
            for (int i = 0; i < pieces.Length; i++)
            {
                var p = pieces[i];
                if (p == null || p.gameObject.layer == 5 || p.transform == actor || p.transform.IsChildOf(actor) || actor.IsChildOf(p.transform)) continue;
                string id = p.pieceId ?? "";
                if (id.StartsWith("ACT_") || id.StartsWith("TRK_") || id.StartsWith("WIN_") || id.StartsWith("user.actor.")) continue;
                var cols = p.GetComponentsInChildren<Collider>(true);
                for (int c = 0; c < cols.Length; c++)
                {
                    var col = cols[c];
                    if (col == null || !col.enabled || col.isTrigger) continue;
                    var bb = col.bounds;
                    if (bb.extents.sqrMagnitude < 1e-8f) continue;
                    if (bb.size.y < 0.004f) continue;
                    float t = EnterSlab(a, dir, len, bb, 0.032f);
                    if (t > 0f && t < best) best = t;
                }
            }
            if (best >= 1f) return to;
            float stop = Mathf.Max(0f, best * len - 0.045f);
            return new Vector3(a.x + dir.x * stop, to.y, a.z + dir.z * stop);
        }

        static float EnterSlab(Vector3 origin, Vector3 dir, float len, Bounds b, float pad)
        {
            float minX = b.min.x - pad, maxX = b.max.x + pad, minZ = b.min.z - pad, maxZ = b.max.z + pad;
            float tMin = 0f, tMax = len;
            if (!Slab(origin.x, dir.x, minX, maxX, ref tMin, ref tMax)) return -1f;
            if (!Slab(origin.z, dir.z, minZ, maxZ, ref tMin, ref tMax)) return -1f;
            if (tMax < 0f || tMin > len) return -1f;
            return Mathf.Clamp01(tMin / len);
        }

        static bool Slab(float o, float d, float lo, float hi, ref float tMin, ref float tMax)
        {
            if (Mathf.Abs(d) < 1e-6f) return o >= lo && o <= hi;
            float t1 = (lo - o) / d, t2 = (hi - o) / d;
            if (t1 > t2) { float tmp = t1; t1 = t2; t2 = tmp; }
            if (t1 > tMin) tMin = t1;
            if (t2 < tMax) tMax = t2;
            return tMin <= tMax;
        }

        void Update()
        {
            if (m_Moves.Count == 0) return;
            if (Sp01ToolRail.Recording || Sp01Session.Replaying || Sp01ExportBridge.FilmBusy) return;
            List<Transform> done = null;
            foreach (var kv in m_Moves)
            {
                var st = kv.Value;
                if (st.actor == null) { (done ??= new List<Transform>()).Add(kv.Key); continue; }
                st.t += Time.deltaTime / Mathf.Max(0.05f, st.duration);
                float u = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(st.t));
                Vector3 pos = Vector3.Lerp(st.startLocal, st.targetLocal, u);
                var island = V5.V5AtollJellyCase.Instance;
                st.actor.localPosition = island ? island.WalkRoute(st.startLocal, st.targetLocal, u) : pos;
                Vector3 d = st.targetLocal - st.startLocal;
                d.y = 0f;
                if (d.sqrMagnitude > 1e-6f)
                {
                    Vector3 wd = st.actor.parent != null ? st.actor.parent.TransformDirection(d.normalized) : d.normalized;
                    st.actor.rotation = Quaternion.Slerp(st.actor.rotation, Quaternion.LookRotation(wd, Vector3.up), Mathf.Clamp01(Time.deltaTime * 8f));
                }
                if (st.gait == null)
                {
                    var perf = FindAnyObjectByType<Sp01Performance>();
                    var anim = st.actor.GetComponentInChildren<Animator>();
                    if (perf != null && perf.gaitClip != null && anim != null && (!perf.gaitClip.isHumanMotion || anim.isHuman))
                        st.gait = new Sp01CastGait(anim, perf.gaitClip);
                }
                st.walked = st.dist * u;
                if (st.gait != null && st.gait.IsValid) st.gait.Sample(st.walked);
                if (st.t >= 1f) (done ??= new List<Transform>()).Add(kv.Key);
            }
            if (done != null)
            {
                for (int i = 0; i < done.Count; i++)
                {
                    if (m_Moves.TryGetValue(done[i], out var st) && st != null)
                    {
                        if (st.gait != null && st.gait.IsValid) st.gait.Sample(0f);
                        st.gait?.Dispose();
                        m_Moves.Remove(done[i]);
                    }
                }
            }
        }

        void OnDestroy()
        {
            foreach (var kv in m_Moves) kv.Value?.gait?.Dispose();
            m_Moves.Clear();
            if (s_Instance == this) s_Instance = null;
        }
    }
}
