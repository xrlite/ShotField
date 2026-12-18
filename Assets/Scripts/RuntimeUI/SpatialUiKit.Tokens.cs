using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>镜场空间 UI 设计令牌：品牌色板、语义状态色、字号层级与圆角/间距常量。</summary>
    public static partial class SpatialUiKit
    {
        public enum TokenRole { Custom, Window, Card, Control, ControlHover, SelectedFill }

        // ── 电影级中性烟熏黑曜石 + 铂金白 + 克制香槟金（R≈G≈B 纯正中性深灰玻璃，去青绿偏色）──
        public static Color Window = new Color32(20, 20, 23, 224);
        public static Color Card = new Color32(32, 32, 36, 218);
        public static Color Control = new Color32(48, 48, 54, 212);
        public static Color ControlHover = new Color32(68, 68, 76, 232);
        public static Color Hairline = new Color(1f, 1f, 1f, 0.20f);
        public static Color MistSilver = new Color32(168, 168, 178, 255);
        public static Color TextPrimary = new Color32(245, 245, 247, 255);
        public static Color TextSecondary = new Color32(168, 168, 178, 255);
        public static Color Gold = new Color32(229, 184, 92, 255);
        public static Color GoldText = new Color32(20, 20, 23, 255);
        public static Color Shadow = new Color(0f, 0f, 0f, 0.28f);

        // ── 语义状态色：选中态为铂金白胶囊 + 深黑反差字；录制红 #FF3B30 ────────────────────
        public static Color SelectedFill = new Color32(245, 245, 247, 246);
        public static Color SelectedAccent = new Color32(20, 20, 23, 255);
        public static Color Success = new Color32(48, 209, 88, 255);
        public static Color Warning = new Color32(255, 146, 48, 255);
        public static Color Error = new Color32(255, 59, 48, 255);
        public static Color Recording = new Color32(255, 59, 48, 255);
        public static Color Disabled = new Color(1f, 1f, 1f, 0.34f);

        // ── 字号层级（px，面板坐标系）───────────────────────────────────────────────────────
        public const float Title = 34f;
        public const float Section = 26f;
        public const float Body = 24f;
        public const float Subtitle = 21f;
        public const float Control22 = 24f;
        public const float Caption = 19f;

        // ── 圆角 / 触控 / 间距规范 ──────────────────────────────────────────────────────────
        public const int CornerWindow = 32;
        public const int CornerCard = 24;
        public const int CornerControl = 14;
        public const float MinTouchHeight = 56f;
        public const float Pad = 28f;
        public const float GapIn = 12f;
        public const float GapOut = 24f;

        /// <summary>玻璃描边色：暗色主题用白 16%，亮色主题用石墨 18%。世界空间图元（Sp01RailGfx）也要用，所以公开。</summary>
        public static Color GlassBorderColor =>
            IsDark ? new Color(1f, 1f, 1f, 0.20f) : new Color(0.20f, 0.22f, 0.25f, 0.18f);

        /// <summary>玻璃顶高光色：暗色主题用中性白 24%，亮色主题 45%（不偏青）。</summary>
        public static Color GlassHighlightColor =>
            IsDark ? new Color(1f, 1f, 1f, 0.24f) : new Color(1f, 1f, 1f, 0.45f);
    }
}
