// 确定性短表演：一段可重播、无随机、无帧率依赖的桌面走位。
//
// 表演来源（验收必须照抄这句）：
//   姿态不是录制的动作捕捉，也不是 Animator 采样；是"归一化进度 u → 位置/朝向"的纯函数，
//   再加 0 / 0.5 / 1.0 三个关键帧写进 ActorTake 作为镜头护照里的表演记录。
//   同一 u 在任何机器、任何帧率下都得到同一姿态，因此 A/B 两机拍的是同一段表演。
//
// 为什么先这样做：现有链路只存演员起止关键帧（Sp01Root.StartTake 就是 0 与 end 两帧），
//   在拿到真实姿态录制通道之前，用一个确定性短动作把 A/B 对照闭环跑通，风险最低。

using System.Collections.Generic;
using ShotField.Core;
using UnityEngine;

namespace ShotField.SP01
{
    [DisallowMultipleComponent]
    public sealed partial class Sp01Performance : MonoBehaviour
    {
        [Tooltip("这段表演的时长（秒）；A/B 两条镜头共用它")]
        public float duration = 3f;

        [Tooltip("主演；留空则找 Stage/SP01Cast/Cast_Red_Protagonist")]
        public Transform lead;

        [Header("主演走位（Cast 本地坐标，桌面 1:1 桌面单位）")]
        public Vector3 leadFrom = new Vector3(-0.32f, 0f, 0.12f);
        public Vector3 leadTo = new Vector3(0.02f, 0f, -0.10f);

        [Tooltip("走位结束后转向的方向（本地）：朝镜头一侧，方便近景看清脸")]
        public Vector3 leadFaceDir = new Vector3(0f, 0f, -1f);

        [Tooltip("主演的走路剪辑；留空则只做整体平移（会像木偶）")]
        public AnimationClip gaitClip;

        Transform m_CastRoot;
        readonly List<Transform> m_HomeTargets = new List<Transform>();
        readonly List<Vector3> m_HomePos = new List<Vector3>();
        readonly List<Quaternion> m_HomeRot = new List<Quaternion>();
        bool m_HomeCaptured;
        BoxCollider m_Deck;
        bool m_DeckResolved;

        public bool IsReady => lead != null;

        void Awake()
        {
            if (lead == null) lead = Sp01EntityRegistry.FindLeadActor();
            if (lead != null) m_CastRoot = lead.parent;
            CaptureHome();
        }

        /// <summary>重开后把表演时长从已存的镜头记录读回来：否则回到 Inspector 默认 3 秒，
        /// 演员走位与成片导出会按 3 秒走完（2026-12-14 实测重开后 duration=3.00）。
        /// 取各镜头目录最新一条里最长的轨迹时长，A/B 共用同一段表演。</summary>
        void Start()
        {
            try
            {
                string folder = Sp01Root.SaveDirOverride;
                if (string.IsNullOrEmpty(folder) || !System.IO.Directory.Exists(folder)) return;
                float best = 0f;
                foreach (var dir in new System.IO.DirectoryInfo(folder).EnumerateDirectories("SC01-S*"))
                {
                    System.IO.FileInfo latest = null;
                    foreach (var f in dir.EnumerateFiles("rev*.json"))
                        if (latest == null || f.LastWriteTimeUtc > latest.LastWriteTimeUtc) latest = f;
                    if (latest == null) continue;
                    var dto = ShotField.Core.ShotPassportStore.Load(latest.FullName);
                    float dur = dto != null && dto.cameraTrajectory != null ? dto.cameraTrajectory.duration : 0f;
                    if (dur > best) best = dur;
                }
                if (best > 0.5f)
                {
                    duration = Mathf.Clamp(best, 3f, 120f);
                    Debug.Log($"[SP01] 恢复表演时长 {duration:F2}s");
                }
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[SP01] 恢复表演时长失败 " + e.GetType().Name);
            }
        }

        static bool IsCastMember(Transform root, Transform t) =>
            t != null && (root.name == "Cast" || root.name == "SP01Cast" || (t.TryGetComponent<Sp01WorldItem>(out var w) && w.Actor));

        void CaptureHome()
        {
            if (m_CastRoot == null || m_HomeCaptured) return;
            m_HomeTargets.Clear();
            m_HomePos.Clear();
            m_HomeRot.Clear();
            for (int i = 0; i < m_CastRoot.childCount; i++)
            {
                var t = m_CastRoot.GetChild(i);
                // 只记演员：Cast_Red_Protagonist 这类旧容器里也有灯/道具，按索引整表还写会把它们一起挪走。
                if (!IsCastMember(m_CastRoot, t)) continue;
                m_HomeTargets.Add(t);
                m_HomePos.Add(t.localPosition);
                m_HomeRot.Add(t.localRotation);
            }
            m_HomeCaptured = true;
        }

        /// <summary>台面范围（Stage 本地）：演员走位绝不能走出沙盘台面，否则录制时人会悬在空中。</summary>
        bool TryDeckRange(Transform space, out float minX, out float maxX, out float minZ, out float maxZ)
        {
            minX = maxX = minZ = maxZ = 0f;
            if (space == null) return false;
            if (!m_DeckResolved)
            {
                m_DeckResolved = true;
                var go = GameObject.Find("Stage/ProjectPreview/Deck");
                m_Deck = go != null ? go.GetComponent<BoxCollider>() : null;
            }
            if (m_Deck == null) return false;
            var b = m_Deck.bounds;
            var a = space.InverseTransformPoint(b.min);
            var c = space.InverseTransformPoint(b.max);
            minX = Mathf.Min(a.x, c.x) + 0.04f;
            maxX = Mathf.Max(a.x, c.x) - 0.04f;
            minZ = Mathf.Min(a.z, c.z) + 0.04f;
            maxZ = Mathf.Max(a.z, c.z) - 0.04f;
            return maxX > minX && maxZ > minZ;
        }

        Vector3 OnDeck(Vector3 local, Transform space)
        {
            if (!TryDeckRange(space, out var minX, out var maxX, out var minZ, out var maxZ)) return local;
            local.x = Mathf.Clamp(local.x, minX, maxX);
            local.z = Mathf.Clamp(local.z, minZ, maxZ);
            return local;
        }

        /// <summary>纯函数：进度 u → 主演本地位置与朝向。u 会被夹到 0..1。</summary>
        public void SampleLead(float u, out Vector3 pos, out Quaternion rot)
        {
            u = Mathf.Clamp01(u);
            pos = Vector3.Lerp(leadFrom, leadTo, u);

            // 前 60% 朝走位方向，后 40% 转向 leadFaceDir —— 观众注意力从"走过去"转到"看着你"。
            var walkDir = (leadTo - leadFrom);
            var face = leadFaceDir.sqrMagnitude > 0.0001f ? leadFaceDir.normalized : Vector3.forward;
            var walkRot = walkDir.sqrMagnitude > 0.0001f
                ? Quaternion.LookRotation(walkDir.normalized, Vector3.up)
                : Quaternion.LookRotation(face, Vector3.up);
            var faceRot = Quaternion.LookRotation(face, Vector3.up);
            rot = u < 0.6f ? walkRot : Quaternion.Slerp(walkRot, faceRot, (u - 0.6f) / 0.4f);
        }

        /// <summary>把整段表演摆到进度 u。其余演员只转头看主演，位置不动。</summary>
        public bool ApplyAt(float u)
        {
            if (lead == null) return false;
            CaptureHome();

            var space = lead.parent;
            KeepRouteOnDeck(space);
            SampleLead(u, out var pos, out var rot);
            lead.localPosition = OnDeck(pos, space);
            lead.localRotation = rot;
            var gait = Gait();
            if (gait != null) gait.Sample(Stride(u));

            // 其他演员：排了走位的按自己的路走，没排的只转头看主演。
            for (int i = 0; i < routes.Count; i++)
            {
                var r = routes[i];
                if (r == null || r.actor == null || r.actor == lead) continue;
                var p = Vector3.Lerp(r.from, r.to, u);
                r.actor.localPosition = OnDeck(p, r.actor.parent);
                var walk = r.to - r.from;
                if (walk.sqrMagnitude > 0.0001f)
                    r.actor.localRotation = Quaternion.LookRotation(walk.normalized, Vector3.up);
                // 排了走位的演员也要有步态：只平移就是滑步（成片里一眼可见）。
                SampleGait(r.actor, walk.magnitude * u);
            }

            if (m_CastRoot != null)
            {
                for (int i = 0; i < m_CastRoot.childCount; i++)
                {
                    var t = m_CastRoot.GetChild(i);
                    if (t == lead || HasRoute(t) || !IsCastMember(m_CastRoot, t)) continue;
                    var dir = pos - t.localPosition;
                    if (dir.sqrMagnitude > 0.0001f)
                        t.localRotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
                }
            }
            return true;
        }

        /// <summary>一位演员的一条走位（Cast 本地坐标）。主演用 leadFrom / leadTo，其余演员进这张表。</summary>
        [System.Serializable]
        public sealed class CastRoute
        {
            public Transform actor;
            public Vector3 from;
            public Vector3 to;
        }

        /// <summary>除主演外其他演员的走位。施工令 06 要求「至少两条运动路径」，一次只能走一个主演不够。</summary>
        public List<CastRoute> routes = new List<CastRoute>();

        bool HasRoute(Transform t)
        {
            for (int i = 0; i < routes.Count; i++) if (routes[i] != null && routes[i].actor == t) return true;
            return false;
        }

        /// <summary>给指定演员排走位端点：主演写 leadFrom / leadTo，其余演员进 routes。</summary>
        public bool SetRouteEnd(Transform actor, bool toEnd)
        {
            if (actor == null) return false;
            var p = actor.localPosition;
            var v = new Vector3(p.x, 0f, p.z);
            if (actor == lead) { if (toEnd) leadTo = v; else leadFrom = v; leadRouteSet = true; return true; }
            var r = routes.Find(x => x != null && x.actor == actor);
            if (r == null) { r = new CastRoute { actor = actor }; routes.Add(r); }
            if (toEnd) r.to = v; else r.from = v;
            return true;
        }

        /// <summary>直接写一位演员的整条走位（读档用，不依赖演员当前站位）。</summary>
        public bool SetRoute(Transform actor, Vector3 from, Vector3 to)
        {
            if (actor == null) return false;
            if (actor == lead) { leadFrom = from; leadTo = to; leadRouteSet = true; return true; }
            var r = routes.Find(x => x != null && x.actor == actor);
            if (r == null) { r = new CastRoute { actor = actor }; routes.Add(r); }
            r.from = from;
            r.to = to;
            return true;
        }

        /// <summary>主演走位是否由用户明确排过。默认 Inspector 值不算——否则换主演时会被当成用户路径交接出去。</summary>
        public bool leadRouteSet;

        /// <summary>指定演员走位的长度（米，Cast 本地）。</summary>
        public float RouteLength(Transform actor)
        {
            if (actor == null) return 0f;
            if (actor == lead) return PathLength;
            var r = routes.Find(x => x != null && x.actor == actor);
            return r == null ? 0f : Vector3.Distance(r.from, r.to);
        }

        /// <summary>换主演：走位与步态都跟着换人，原位姿与步态采样器要重新抓一遍。两位演员的路径都不丢。</summary>
        public void SetLead(Transform actor)
        {
            if (actor == null) { lead = null; m_CastRoot = null; m_HomeCaptured = false; DisposeGaits(); return; }
            if (actor == lead) return;
            // 旧主演**用户排过**走位才交接给 routes；新主演若已在 routes 里，把它的路径提上来。
            if (lead != null && leadRouteSet && !HasRoute(lead))
                routes.Add(new CastRoute { actor = lead, from = leadFrom, to = leadTo });
            leadRouteSet = false;
            var existing = routes.Find(x => x != null && x.actor == actor);
            if (existing != null) { leadFrom = existing.from; leadTo = existing.to; routes.Remove(existing); }

            lead = actor;
            m_CastRoot = actor.parent;
            m_HomeCaptured = false;
            m_RouteSeeded = false;
            m_HomeTargets.Clear();
            m_HomePos.Clear();
            m_HomeRot.Clear();
            DisposeGaits();
            CaptureHome();
            if (!Sp01Projects.Example) KeepRouteOnDeck(actor.parent);
        }

        /// <summary>把主演当前站位记成走位的起点或终点（Cast 本地坐标）。用户把演员拖到位后点一下即可。</summary>
        public bool SetPathEnd(bool toEnd)
        {
            if (lead == null) return false;
            var p = lead.localPosition;
            var v = new Vector3(p.x, 0f, p.z);
            if (toEnd) leadTo = v; else leadFrom = v;
            return true;
        }

        /// <summary>走位长度（米，Cast 本地）。起点终点重合时为 0，表演会原地不动。</summary>
        public float PathLength =>
            Vector3.Distance(new Vector3(leadFrom.x, 0f, leadFrom.z), new Vector3(leadTo.x, 0f, leadTo.z));

        /// <summary>已走距离（米）：步态相位靠它推进，而不是靠时间，所以停住脚就不滑。</summary>
        float Stride(float u)
        {
            var a = new Vector3(leadFrom.x, 0f, leadFrom.z);
            var b = new Vector3(leadTo.x, 0f, leadTo.z);
            return Vector3.Distance(a, b) * Mathf.Clamp01(u);
        }

        /// <summary>懒建/自愈步态采样器：图失效就重建，否则播放会静默停摆（人物变木偶）。</summary>
        Sp01CastGait Gait() => GaitOf(lead);

        /// <summary>
        /// 用户没排过走位时，场景里残留的旧端点（换项目 / 换比例后仍在旧坐标）可能落在台面外，
        /// 录制时人就会悬在空中。发现越界就按演员当下站位重排一段台面内走位。
        /// 只做一次：之后端点就是用户的。
        /// </summary>
        void KeepRouteOnDeck(Transform space)
        {
            if (leadRouteSet || m_RouteSeeded) return;
            if (!TryDeckRange(space, out var minX, out var maxX, out var minZ, out var maxZ)) return;
            bool fromOut = leadFrom.x < minX || leadFrom.x > maxX || leadFrom.z < minZ || leadFrom.z > maxZ;
            bool toOut = leadTo.x < minX || leadTo.x > maxX || leadTo.z < minZ || leadTo.z > maxZ;
            if (!fromOut && !toOut) { m_RouteSeeded = true; return; }
            var home = OnDeck(lead != null ? lead.localPosition : Vector3.zero, space);
            leadFrom = home;
            leadTo = OnDeck(home + new Vector3(0.18f, 0f, -0.12f), space);
            m_RouteSeeded = true;
        }

        bool m_RouteSeeded;

        /// <summary>恢复全员原位：演出结束必须调用，否则布局会被表演污染。</summary>
        public void Restore()
        {
            if (!m_HomeCaptured) return;
            for (int i = 0; i < m_HomeTargets.Count; i++)
            {
                var t = m_HomeTargets[i];
                if (t == null) continue;
                t.localPosition = m_HomePos[i];
                t.localRotation = m_HomeRot[i];
            }
            ResetGaits();
        }

        /// <summary>产出一份可进镜头护照的表演记录：起点 / 中点 / 终点三帧 + 时长。</summary>
        public ActorTake BuildTake()
        {
            var take = new ActorTake
            {
                takeId = "SP01_AB_Perf01",
                actorId = lead != null ? lead.name : "Cast_Red_Protagonist",
                duration = duration
            };

            SampleLead(0f, out var p0, out var r0);
            SampleLead(0.5f, out var p1, out var r1);
            SampleLead(1f, out var p2, out var r2);
            var space = lead != null ? lead.parent : null;
            p0 = OnDeck(p0, space); p1 = OnDeck(p1, space); p2 = OnDeck(p2, space);
            take.AddKeyframe(0f, p0, r0, "perf_start");
            take.AddKeyframe(duration * 0.5f, p1, r1, "perf_mid");
            take.AddKeyframe(duration, p2, r2, "perf_end");
            return take;
        }

        // ── 录制期实拍推进：录制一开始，演员就按时长真的走完这条走位 ──
        // 为什么放在本类：Sp01Root 已 195 行贴着 200 红线，表演推进属于表演自己的职责，
        // 由它自己监听“当前是否在录制”，Sp01Root 一行都不用改。
        bool  m_Live;
        float m_LiveStart;

        /// <summary>录制中为 true；供 HUD / 探针判断表演是否在跑。</summary>
        public bool IsPerforming => m_Live;

        /// <summary>当前推进进度 0..1，非录制期返回 0。</summary>
        public float LiveProgress => m_Live ? Mathf.Clamp01((Time.time - m_LiveStart) / Mathf.Max(0.01f, duration)) : 0f;

        void Update()
        {
            if (!IsReady) return;
            var root = Sp01Root.Instance;
            var rec = root != null ? root.Recorder : null;
            bool recording = rec != null && rec.CurrentState.ToString() == "Recording";
            // 停拍回到原位：表演只借用演员，不能把导演摆好的调度留在走位终点。
            if (!recording) { if (m_Live) Restore(); m_Live = false; return; }
            if (!m_Live) { m_Live = true; m_LiveStart = Time.time; }
            ApplyAt(LiveProgress);
        }
    }
}
