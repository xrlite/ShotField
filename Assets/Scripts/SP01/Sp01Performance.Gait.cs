// Sp01Performance 的多演员步态（partial）：每位走位演员各持一份骨骼步态采样器。
//
// 为什么单独一个文件：主演一份采样器塞在主文件里已经够用，但「排了走位的演员也要走路」
// 是本轮新增（成片里非主演只平移 = 滑步，2026-12-13 逐帧自查实锤），
// 主文件已贴着 200 行红线，不往里加。

using System.Collections.Generic;
using UnityEngine;

namespace ShotField.SP01
{
    public sealed partial class Sp01Performance
    {
        readonly Dictionary<Transform, Sp01CastGait> m_Gaits = new Dictionary<Transform, Sp01CastGait>();

        /// <summary>按演员取步态采样器；图失效就重建。没有 Animator 或没有剪辑就返回 null（退回平移）。</summary>
        Sp01CastGait GaitOf(Transform actor)
        {
            if (actor == null || gaitClip == null) return null;
            if (m_Gaits.TryGetValue(actor, out var g) && g != null && g.IsValid) return g;
            var anim = actor.GetComponentInChildren<Animator>();
            if (anim == null || (gaitClip.isHumanMotion && !anim.isHuman)) return null;
            g = new Sp01CastGait(anim, gaitClip);
            m_Gaits[actor] = g;
            return g;
        }

        /// <summary>按已走距离（Cast 本地米，与主演同一口径）推这位演员的步态相位。</summary>
        void SampleGait(Transform actor, float meters)
        {
            var g = GaitOf(actor);
            if (g != null) g.Sample(meters);
        }

        /// <summary>把已建过的步态全部放回站立相位（恢复原位时调用）。</summary>
        void ResetGaits()
        {
            foreach (var kv in m_Gaits)
                if (kv.Value != null && kv.Value.IsValid) kv.Value.Sample(0f);
        }

        internal void RebindActor(Transform actor)
        {
            if (m_Gaits.TryGetValue(actor, out var gait)) gait?.Dispose();
            m_Gaits.Remove(actor);
            if (actor == lead || HasRoute(actor)) GaitOf(actor);
        }

        void DisposeGaits()
        {
            foreach (var kv in m_Gaits)
                if (kv.Value != null) kv.Value.Dispose();
            m_Gaits.Clear();
        }

        void OnDestroy() => DisposeGaits();
    }
}
