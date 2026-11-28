using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 题材无关的编队解算：给「阵营 + 序号」算出该站哪。纯函数、无状态、不碰 NavMesh，
    /// 因此可单元测试，也可被沙盘 / 1:1 两个尺度共用。
    /// 所有输入输出都在世界坐标，内部先用「台面半径比例」算再乘半径，避免单位错。
    /// </summary>
    public static class NpcFormationSolver
    {
        /// <summary>阵营起始点：多阵营沿前向轴对开，单阵营就在中心。radius = 台面半径（世界米）。</summary>
        public static Vector3 FactionAnchor(NpcScenarioSpec spec, int factionIndex, int factionCount,
                                            Vector3 center, Vector3 forward, float radius)
        {
            if (factionCount <= 1) return center;
            Vector3 f = Flat(forward);
            float side = factionIndex - (factionCount - 1) * 0.5f;   // -0.5, +0.5 ...
            float gap = Mathf.Max(spec.engageRange, 0.2f) * 0.9f * radius;
            return center + f * (side * gap);
        }

        /// <summary>
        /// 某阵营内第 index 个成员的站位（世界坐标）。
        /// memberCount = 本阵营**实到人数**；传 0 表示退回 spec.filesPerRank（单排旧行为）。
        /// 居中一律按「本排实到人数」而非「排容量」——否则 5 人排进 6 槽会整体偏半个间距（2026-11-29 修）。
        /// </summary>
        public static Vector3 Slot(NpcScenarioSpec spec, int index, int factionIndex, int factionCount,
                                   Vector3 center, float radius, Vector3 forward, int memberCount = 0)
        {
            Vector3 anchor = FactionAnchor(spec, factionIndex, factionCount, center, forward, radius);
            Vector3 f = Flat(forward);
            Vector3 r = new Vector3(f.z, 0f, -f.x);                  // 右向
            float spacing = spec.spacing * radius;
            float depth = spec.rankDepth * radius;

            // 本阵营实到人数：未给就退回单排容量，保持旧调用语义不变
            int per = memberCount > 0 ? memberCount : spec.filesPerRank;
            int files = Mathf.Max(spec.filesPerRank, 1);

            switch (spec.formation)
            {
                case NpcFormationKind.Line:
                    return anchor + r * Offset1D(index, per, spacing);

                case NpcFormationKind.Column:
                    return anchor + f * Offset1D(index, per, depth);

                case NpcFormationKind.Grid:
                    return anchor + GridOffset(index, files, per, spacing, depth, f, r);

                case NpcFormationKind.Wedge:
                    return anchor + WedgeOffset(index, per, spacing, depth, f, r);

                case NpcFormationKind.NavalLine:
                    // 战列线：同排拉长，第二排后错半个间距，读作舷侧对射
                    return anchor + r * (Offset1D(index, per, spacing) * 1.6f)
                                  + f * (index % 2 == 0 ? 0f : depth * 0.5f);

                default: // Scatter
                    return anchor + ScatterOffset(spec, index, radius);
            }
        }

        /// <summary>朝向：优先看对手阵营，没有对手就沿前向。</summary>
        public static Vector3 Facing(Vector3 self, Vector3 opponentAnchor, Vector3 forward)
        {
            Vector3 d = Flat(opponentAnchor - self);
            return d.sqrMagnitude < 1e-6f ? Flat(forward) : d.normalized;
        }

        // ---- 内部 ----

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude < 1e-6f ? Vector3.forward : v.normalized;
        }

        private static float Offset1D(int index, int count, float step)
        {
            int safe = Mathf.Max(count, 1);
            return (index - (safe - 1) * 0.5f) * step;
        }

        private static Vector3 GridOffset(int index, int files, int per, float spacing, float depth,
                                          Vector3 f, Vector3 r)
        {
            int safe = Mathf.Max(files, 1);
            int row = index / safe;
            int col = index % safe;
            // 本排实到人数 = min(排容量, 该阵营剩余人数)
            int remaining = Mathf.Max(per - row * safe, 1);
            int inRow = Mathf.Min(safe, remaining);
            return r * Offset1D(col, inRow, spacing) + f * (row * depth);
        }

        private static Vector3 WedgeOffset(int index, int per, float spacing, float depth,
                                           Vector3 f, Vector3 r)
        {
            // 第 n 排有 n+1 个位置，索引按三角形累加反解
            int row = 0;
            int consumed = 0;
            while (consumed + (row + 1) <= index) { consumed += row + 1; row++; }
            int col = index - consumed;
            // 末排可能不满：仍按本排实到人数居中，间距保持配方值（选 A 方案，不摊满排宽）
            int remaining = Mathf.Max(per - consumed, 1);
            int inRow = Mathf.Min(row + 1, remaining);
            return r * Offset1D(col, inRow, spacing) + f * (row * depth);
        }

        private static Vector3 ScatterOffset(NpcScenarioSpec spec, int index, float radius)
        {
            // 稳定伪随机：同一 index 每次结果一致，便于复现截图
            float a = Mathf.Repeat(index * 0.6180339887f, 1f) * Mathf.PI * 2f;
            float b = Mathf.Repeat(index * 0.4142135624f, 1f);
            float d = Mathf.Sqrt(b) * spec.spread * radius;
            return new Vector3(Mathf.Cos(a) * d, 0f, Mathf.Sin(a) * d);
        }
    }
}
