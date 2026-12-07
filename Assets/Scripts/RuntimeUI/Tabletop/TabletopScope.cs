using System;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 沙盘底座五态（2026-12-01 美术定版：L0 + 两条白模）：
    ///   Interior = 场景已有的 MiniSet_Living（客厅，SceneOrbBuilder 生成）
    ///   Street   = 场景已有的 MiniSet_Street（霓虹夜街，7 节点 6 渲染器）
    ///   Space    = 程序化白模 MiniSet_Space（太空舱，最高 1.200 本地 = 60.0 mm）
    ///   Cloud    = 程序化白模 MiniSet_Cloud（云海山巅，最高 1.180 本地 = 59.0 mm）
    ///   Neutral  = 程序化八角测量网格（无主题时的中性空台面）
    /// 前两类来自场景资产，后三类全部运行时生成，全程只切 SetActive、不改场景。
    /// </summary>
    public enum TabletopScope
    {
        Interior = 0,
        Street = 1,
        Space = 2,
        Cloud = 3,
        Neutral = 4
    }

    /// <summary>题材 → 底座五态的判定。纯字符串匹配，不碰场景、不发网络请求。</summary>
    public static class TabletopScopeDetector
    {
        // 街景优先：追车/城市题材直接用场景已有的 MiniSet_Street。
        private static readonly string[] StreetKeywords =
        {
            "追车", "夜街", "街头", "街道", "城市", "赛道", "立交", "霓虹", "车流", "街区",
            "street", "city", "chase", "traffic"
        };

        // 太空舱白模：科幻/航天类。
        private static readonly string[] SpaceKeywords =
        {
            "科幻", "太空", "飞船", "星际", "太空舱", "失重", "空间站", "sci-fi", "space", "spaceship"
        };

        // 云海白模：仙侠/古风类。
        private static readonly string[] CloudKeywords =
        {
            "仙侠", "御剑", "山巅", "云海", "云巅", "古风", "剑修", "xianxia", "cloud"
        };

        // 仍属"非室内"但没有专属套件的题材 → 中性网格，不许拿客厅或街景硬凑。
        private static readonly string[] NeutralKeywords =
        {
            "荒野", "废土", "户外", "广场", "外景", "outdoor",
            "文具", "铅笔", "橡皮", "大蛋", "微缩", "二次元", "动漫", "stationery", "anime"
        };

        /// <summary>判定底座五态。空文本或未命中明确室内词时优先中性开放台面，不再强塞进客厅。</summary>
        public static TabletopScope Detect(string rawText)
        {
            if (string.IsNullOrWhiteSpace(rawText)) return TabletopScope.Neutral;
            if (rawText.Contains("内景") && rawText.Contains("客厅")) return TabletopScope.Interior;
            if (Match(rawText, StreetKeywords)) return TabletopScope.Street;
            if (Match(rawText, SpaceKeywords)) return TabletopScope.Space;
            if (Match(rawText, CloudKeywords)) return TabletopScope.Cloud;
            if (Match(rawText, NeutralKeywords)) return TabletopScope.Neutral;
            return TabletopScope.Neutral;
        }

        private static bool Match(string text, string[] keywords)
        {
            foreach (var kw in keywords)
                if (text.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }
    }
}
