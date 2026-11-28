using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 意图 → 位移的翻译层：给「意图 + 编队槽位 + 阵营推进量」，算出该成员这一 tick 站在哪。
    /// 纯函数、无状态，不读 spec、不读 MonoBehaviour 字段——所有依赖都由调用方作为参数传入，因此可单测。
    /// 与 NpcUtilityBrain 的关系：Brain 决定「做什么」，本类决定「因此站在哪」，是同一条流水线的两步。
    /// </summary>
    internal static class NpcIntentPlacement
    {
        /// <param name="progress">0..1 推进阶段。Wander 的抖动相位按它走时间轴，所以必须传进来——
        /// 传值而不是读字段，是本类能保持纯函数的前提。</param>
        public static Vector3 OffsetFor(NpcIntent intent, Vector3 slot, int index,
                                        Vector3 advanceVec, Vector3 retreatVec,
                                        float jitterRadius, float progress)
        {
            switch (intent)
            {
                case NpcIntent.Retreat:
                    // 退避语义：从「我该在的位置」往后退一步，**不取消阵营推进**。
                    // 若写成 slot + retreatVec，退的人会同时放弃 advanceVec，等于退两步（一步退 + 一步白走）。
                    // 前提假设：退避是按阵营镜像给的（f0 向 −fwd、f1 向 +fwd），当前只有少数成员会退时成立。
                    // 若将来 skittishWeight 调高、退的人变多，两阵营同时镜像退会把对手越推越远——
                    // 那时需要改成「只让士气低的一侧退」，否则 separation 会被撑破。
                    return slot + advanceVec + retreatVec;

                case NpcIntent.Wander:
                    // 就地抖动，不换槽位。双频（1.7 / 2.3）比匀速圆周更像活人；
                    // 合矢长归一化到 jitterRadius，判据「|offset| ≤ jitterRadius」才判得动（未归一化时上限是 √2 倍）。
                    // 抖动平面是世界 XZ（forward 非 +Z 时与编队平面不重合）；全向抖动视觉无害，暂不抽象。
                    float jx = Mathf.Sin(index * 1.7f + progress * 6.28f);
                    float jz = Mathf.Cos(index * 2.3f + progress * 6.28f);
                    float jn = Mathf.Sqrt(jx * jx + jz * jz);
                    if (jn > 1e-5f) { jx = jx / jn * jitterRadius; jz = jz / jn * jitterRadius; }
                    return slot + advanceVec + new Vector3(jx, 0f, jz);

                default:
                    // Advance / Engage / Hold 落点相同：可见的是「整个阵营在推进」，个体差异交给 Wander 与 Retreat
                    return slot + advanceVec;
            }
        }
    }
}
