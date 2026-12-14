using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>镜场空间 UI 设计令牌：品牌色板、语义状态色、字号层级与圆角/间距常量。</summary>
    public static partial class SpatialUiKit
    {
        public enum TokenRole { Custom, Window, Card, Control, ControlHover, SelectedFill }

        // ── 品牌色板（暖米白 #F2EFE9 / 深石墨 #23262B / 雾银灰 #8A8F96 / 香槟金 #C9A961）────
        public static Color Window = new Color32(35, 38, 43, 235);
        public static Color Card = new Color32(46, 50, 56, 228);
        public static Color Control = new Color32(58, 64, 71, 236);
        public static Color ControlHover = new Color32(74, 81, 90, 245);
        public static Color Hairline = new Color(1f, 1f, 1f, 0.16f);
        public static Color MistSilver = new Color32(138, 143, 150, 255);
        public static Color TextPrimary = new Color32(242, 239, 233, 255);
        public static Color TextSecondary = new Color32(176, 180, 186, 255);
        public static Color Gold = new Color32(201, 169, 97, 255);
        public static Color GoldText = new Color32(30, 27, 20, 255);
        public static Color Shadow = new Color(0f, 0f, 0f, 0.34f);

        // ── 语义状态色 ──────────────────────────────────────────────────────────────────────
        public static Color SelectedFill = new Color32(64, 70, 79, 250);
        public static Color SelectedAccent = Gold;
        public static Color Success = new Color32(79, 168, 114, 255);
        public static Color Warning = new Color32(212, 154, 66, 255);
        public static Color Error = new Color32(209, 86, 78, 255);
        public static Color Recording = new Color32(217, 75, 67, 255);
        public static Color Disabled = new Color(1f, 1f, 1f, 0.35f);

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
            IsDark ? new Color(1f, 1f, 1f, 0.16f) : new Color(0.20f, 0.22f, 0.25f, 0.18f);

        /// <summary>玻璃顶高光色：暗色主题 22%，亮色主题 45%。</summary>
        public static Color GlassHighlightColor =>
            IsDark ? new Color(1f, 1f, 1f, 0.22f) : new Color(1f, 1f, 1f, 0.45f);
    }
}
