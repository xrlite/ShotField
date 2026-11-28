using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>NPC 意图集合。刻意只有 5 个——意图多了就变成行为树，维护成本会翻倍。</summary>
    public enum NpcIntent
    {
        Hold,     // 原地守着（等指令 / 摆姿势）
        Advance,  // 向对手推进
        Engage,   // 已进交战距离，停住对峙
        Retreat,  // 退，拉开距离
        Wander    // 只在自己区域游走（城镇 / 自然风光）
    }

    /// <summary>一次决策的输入快照。用 struct + in 传参，避免每帧分配。</summary>
    public struct NpcBrainInput
    {
        public float distance;      // 到对手阵营锚点（世界米）
        public float engageRange;   // 交战距离（世界米）
        public float holdRange;     // 停住距离（世界米）
        public float morale;        // 0..1，受士气衰减影响
        public float phase;         // 每体相位 0..1，用于错开决策节奏
        public bool hasOpponent;
        public NpcTemperament temperament;
        public NpcIntent previous;
    }

    /// <summary>
    /// 效用评分式 NPC 判定（GTA 那类"看起来有想法"的做法本质是：少量意图 + 加权打分 + 滞回，
    /// 不是大模型）。纯静态、无状态、无 Unity 依赖，可单测。
    /// 为什么不复用 ActorNpcRoamController：那是「全局随机漫步」一个动作，没有意图概念，
    /// 也无法表达阵营、距离与士气；漫步被收编为本类的 Wander 意图，原控制器保留其开关与参数。
    /// </summary>
    public static class NpcUtilityBrain
    {
        private const float Hysteresis = 0.12f;   // 上次意图的粘性，防止抖动

        public static NpcIntent Decide(in NpcBrainInput i)
        {
            if (!i.hasOpponent) return NpcIntent.Wander;

            float hold = Score(i, NpcIntent.Hold);
            float advance = Score(i, NpcIntent.Advance);
            float engage = Score(i, NpcIntent.Engage);
            float retreat = Score(i, NpcIntent.Retreat);
            float wander = Score(i, NpcIntent.Wander);

            return ArgMax(hold, advance, engage, retreat, wander);
        }

        /// <summary>单个意图的分数。调用方不必关心中间量。</summary>
        public static float Score(in NpcBrainInput i, NpcIntent intent)
        {
            float engageRange = Mathf.Max(i.engageRange, 0.0001f);
            float norm = i.distance / engageRange;            // <1 已进场，>1 还在外
            float bias = i.previous == intent ? Hysteresis : 0f;
            float t = Trait(i.temperament, intent);
            float s;

            switch (intent)
            {
                case NpcIntent.Hold:
                    s = 0.55f + 0.35f * i.morale - 0.25f * Mathf.Abs(norm - 0.9f);
                    break;
                case NpcIntent.Advance:
                    s = 0.35f + 0.75f * (1f - Mathf.Clamp01(norm)) * (0.4f + 0.6f * i.morale);
                    break;
                case NpcIntent.Engage:
                    s = norm < 1.05f ? 0.85f + 0.3f * i.morale - 0.3f * norm : 0.05f;
                    break;
                case NpcIntent.Retreat:
                    s = (1f - i.morale) * 0.9f + 0.35f * (1f - Mathf.Clamp01(norm));
                    break;
                default: // Wander
                    s = 0.30f + 0.25f * i.phase;
                    break;
            }

            return s * t + bias;
        }

        /// <summary>气质只缩放权重，不改变意图集合。</summary>
        private static float Trait(NpcTemperament temperament, NpcIntent intent)
        {
            switch (temperament)
            {
                case NpcTemperament.Aggressive:
                    return intent == NpcIntent.Advance || intent == NpcIntent.Engage ? 1.35f
                         : intent == NpcIntent.Retreat ? 0.55f : 1f;
                case NpcTemperament.Skittish:
                    return intent == NpcIntent.Retreat ? 1.45f
                         : intent == NpcIntent.Advance ? 0.65f : 1f;
                case NpcTemperament.Wanderer:
                    return intent == NpcIntent.Wander ? 1.60f
                         : intent == NpcIntent.Advance ? 0.7f : 1f;
                default: // Steady
                    return intent == NpcIntent.Hold ? 1.25f : 1f;
            }
        }

        private static NpcIntent ArgMax(float hold, float advance, float engage, float retreat, float wander)
        {
            NpcIntent best = NpcIntent.Hold;
            float bestScore = hold;
            if (advance > bestScore) { best = NpcIntent.Advance; bestScore = advance; }
            if (engage > bestScore) { best = NpcIntent.Engage; bestScore = engage; }
            if (retreat > bestScore) { best = NpcIntent.Retreat; bestScore = retreat; }
            if (wander > bestScore) { best = NpcIntent.Wander; }
            return best;
        }
    }
}
