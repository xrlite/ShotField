// Sp01Performance 的走位层（partial）：多位演员的路径数据，以及排 / 换人 / 读档入口。
//
// 为什么单独成文件：主文件 377 行，超出 350 行红线（2026-12-14 熵巡检）。
// 这里只放「路径怎么排、怎么换主演、怎么读回」，推进与姿态采样仍在主文件。

using System.Collections.Generic;
using UnityEngine;

namespace ShotField.SP01
{
    public sealed partial class Sp01Performance
    {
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
    }
}
