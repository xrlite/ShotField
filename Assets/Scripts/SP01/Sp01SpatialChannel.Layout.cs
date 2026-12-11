// Sp01SpatialChannel 的布局发布层（partial）：场景摆放 → 权威项目状态的唯一出口。
//
// 旧写法把 Sp01Piece 的 Stage 本地坐标直接塞进 UnifiedProjectState，导致：
//   1) 只有道具进表，演员/机位不在同一张表里；
//   2) 本地坐标与世界坐标混存，Stage 一换尺度就漂；
//   3) 键是 pieceId（ACT_/TRK_ 等 UI 也混在里面）。
// 现在统一走 Sp01EntityRegistry：语义 id + 沙盘米基准，演员/道具/机位同一张表。

using System.Collections.Generic;
using ShotField.Core;

namespace ShotField.SP01
{
    public sealed partial class Sp01SpatialChannel
    {
        /// <summary>
        /// 把当前场景推入权威项目状态并推进 revision；返回本次参与摆放的物件数（保持旧返回值语义）。
        /// </summary>
        public int PublishLayout(IReadOnlyList<Sp01Piece> pieces)
        {
            int n = 0;
            if (pieces != null)
            {
                for (int i = 0; i < pieces.Count; i++)
                {
                    var p = pieces[i];
                    if (p == null || string.IsNullOrEmpty(p.pieceId)) continue;
                    if (p.pieceId.StartsWith("ACT_") || p.pieceId.StartsWith("TRK_")) continue;
                    n++;
                }
            }
            Sp01EntityRegistry.Publish(UnifiedProjectState.Current, "sp01-layout-commit");
            return n;
        }
    }
}
