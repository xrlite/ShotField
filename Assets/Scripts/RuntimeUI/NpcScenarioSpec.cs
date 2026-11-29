using System;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>队形拓扑。题材只选一个枚举，不为每种题材写一个类。</summary>
    public enum NpcFormationKind
    {
        Line,       // 横排：城墙守卫、迎宾
        Column,     // 纵队：行军、舰队纵列
        Wedge,      // 楔形：冲锋
        Scatter,    // 散点：城镇行人、自然风光
        Grid,       // 方阵：军阵、星舰编队
        NavalLine   // 战列线：海战并舷对射
    }

    /// <summary>气质只影响效用权重，不改变行为集合。</summary>
    public enum NpcTemperament
    {
        Steady,     // 稳：爱原地守
        Aggressive, // 冲：爱压向对手
        Skittish,   // 怯：易退、爱躲
        Wanderer    // 逛：只在自家区域游走
    }

    /// <summary>
    /// 题材无关的场景配方。军队 / 星舰 / 海战 / 城镇自然风光 = 同一组字段的不同取值，
    /// 由 <see cref="NpcCrowdDirector"/> 消费；新增题材只加一个静态工厂，不加新类。
    /// 所有距离均以「台面半径的比例」表达（1 = 台面边缘），因此沙盘与 1:1 共用同一份配方。
    /// </summary>
    [Serializable]
    public sealed class NpcScenarioSpec
    {
        [Header("身份")]
        public string displayName = "城镇漫游";

        [Header("编队")]
        public NpcFormationKind formation = NpcFormationKind.Scatter;
        public int filesPerRank = 4;        // 每排人数（Line/Grid）或每列人数（Column）
        public float spacing = 0.09f;       // 同排间距（台面半径比例）
        public float rankDepth = 0.14f;     // 排间距（台面半径比例）
        public float spread = 0.55f;        // Scatter 的散布半径（台面半径比例）

        [Header("推进")]
        public float advanceSpeed = 0.05f;  // 台面半径 / 秒
        public float engageRange = 0.30f;   // 进入交战距离（台面半径比例）
        public float holdRange = 0.18f;     // 停住不再压近的距离

        [Header("群体")]
        [Range(1, 4)] public int factions = 2;
        public float moraleDecay = 0.12f;   // 每秒士气衰减，影响「退」的评分
        public float jitter = 0.06f;        // 每体相位随机，防止整齐得像机器人

        [Header("气质分布（四项权重，自动归一）")]
        public float steadyWeight = 0.4f;
        public float aggressiveWeight = 0.3f;
        public float skittishWeight = 0.2f;
        public float wanderWeight = 0.1f;

        /// <summary>按序号稳定分配气质：同一 NPC 每次运行气质一致，便于复现。</summary>
        public NpcTemperament TemperamentOf(int index)
        {
            float total = steadyWeight + aggressiveWeight + skittishWeight + wanderWeight;
            if (total <= 0f) return NpcTemperament.Steady;
            // 用黄金比散列做稳定伪随机，避免每次 Random 导致气质漂移
            float h = Mathf.Repeat(index * 0.6180339887f, 1f) * total;
            if (!(h < steadyWeight)) h -= steadyWeight; else return NpcTemperament.Steady;
            if (!(h < aggressiveWeight)) h -= aggressiveWeight; else return NpcTemperament.Aggressive;
            if (h < skittishWeight) return NpcTemperament.Skittish;
            return NpcTemperament.Wanderer;
        }

        /// <summary>
        /// 配方自检：Wedge 的每阵营人数若不是三角数（1/3/6/10…），末排会被截断并向中间收拢。
        /// 返回提示文案，没问题返回 null。**只警告不阻止运行**——人数不匹配应当被声明，不该被隐藏。
        /// </summary>
        public string ValidateFor(int perFaction)
        {
            if (formation != NpcFormationKind.Wedge || perFaction <= 0) return null;
            int filled = 0;
            int row = 0;
            while (filled < perFaction) { row++; filled += row; }
            if (filled == perFaction) return null;
            return $"[NpcScenarioSpec] {displayName}: Wedge 每阵营 {perFaction} 人不是三角数(1/3/6/10…)，"
                 + $"末排将被截断并向中间收拢（标准应为 {filled} 人成整排）。";
        }

        // ═══ 2026-11-29 编队间距按实际尺寸重标（B 工位） ═══
        // 依据：代理真实网格直径 0.05 m（0.0616 是 4 具带 90° 旋转的 AABB，不再用），
        //       要求相邻中心距 = 0.05 × 1.3 = 0.065 m；
        //       spacing 是「台面半径比例」，tableRadius = 0.39 →
        //       目标 spacing = 0.05 × 1.3 ÷ 0.39 = 0.1667。
        // 统一放大倍数 k = 0.1667 / 0.055 = 3.0303，四个题材各自乘 k，
        // 保持原有相对关系（Army 最密、Naval 最疏），不拉平成同一个数。
        // spacing 与 holdRange 同步放大：旧 Army 纵深 0.0624 m < 新同排 0.065 m 会别扭。

        public static NpcScenarioSpec Army(int files = 6)
        {
            return new NpcScenarioSpec
            {
                displayName = "两军对峙", formation = NpcFormationKind.Grid,
                filesPerRank = files,
                // spacing 旧 0.055 → 新 0.1667（= 0.05 × 1.3 ÷ 0.39），世界间距 0.0215 → 0.0650 m
                spacing = 0.1667f,
                rankDepth = 0.10f,
                advanceSpeed = 0.035f, engageRange = 0.26f,
                // holdRange 旧 0.16 → 新 0.4848（同 k），世界纵深 0.0624 → 0.1891 m
                holdRange = 0.4848f,
                factions = 2, moraleDecay = 0.55f, jitter = 0.03f,
                steadyWeight = 0.45f, aggressiveWeight = 0.4f,
                skittishWeight = 0.1f, wanderWeight = 0.05f
            };
        }

        public static NpcScenarioSpec Fleet(int files = 5)
        {
            return new NpcScenarioSpec
            {
                displayName = "星舰编队", formation = NpcFormationKind.Wedge,
                filesPerRank = files,
                // spacing 旧 0.10 → 新 0.3030（同 k），世界间距 0.0390 → 0.1181 m
                spacing = 0.3030f,
                rankDepth = 0.13f,
                advanceSpeed = 0.06f, engageRange = 0.32f,
                // holdRange 旧 0.20 → 新 0.6061，世界纵深 0.0780 → 0.2364 m
                holdRange = 0.6061f,
                factions = 2, moraleDecay = 0.08f, jitter = 0.02f,
                steadyWeight = 0.55f, aggressiveWeight = 0.25f,
                skittishWeight = 0.1f, wanderWeight = 0.1f
            };
        }

        public static NpcScenarioSpec Naval(int files = 5)
        {
            return new NpcScenarioSpec
            {
                displayName = "海战对射", formation = NpcFormationKind.NavalLine,
                filesPerRank = files,
                // spacing 旧 0.13 → 新 0.3939（同 k），世界间距 0.0507 → 0.1536 m（战列线本就最疏）
                spacing = 0.3939f,
                rankDepth = 0.09f,
                advanceSpeed = 0.03f, engageRange = 0.30f,
                // holdRange 旧 0.22 → 新 0.6667，世界纵深 0.0858 → 0.2600 m
                holdRange = 0.6667f,
                factions = 2, moraleDecay = 0.10f, jitter = 0.04f,
                steadyWeight = 0.5f, aggressiveWeight = 0.3f,
                skittishWeight = 0.15f, wanderWeight = 0.05f
            };
        }

        public static NpcScenarioSpec Town(int files = 3)
        {
            return new NpcScenarioSpec
            {
                displayName = "城镇自然风光", formation = NpcFormationKind.Scatter,
                filesPerRank = files,
                // spacing 旧 0.10 → 新 0.3030（同 k）。Scatter 实际用 spread 散布，spacing 仅保持一致口径
                spacing = 0.3030f,
                rankDepth = 0.10f, spread = 0.62f,
                advanceSpeed = 0.02f, engageRange = 0.0f,
                // holdRange 旧 0 → 仍 0（城镇无阵营对抗，不存在"停住距离"）
                holdRange = 0.0f,
                factions = 1, moraleDecay = 0f, jitter = 0.18f,
                steadyWeight = 0.2f, aggressiveWeight = 0f,
                skittishWeight = 0.1f, wanderWeight = 0.7f
            };
        }
    }
}
