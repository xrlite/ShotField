using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>镜场空间 UI 设计令牌：品牌色板、语义状态色、字号层级与圆角/间距常量。</summary>
    public static partial class SpatialUiKit
    {
        public enum TokenRole { Custom, Window, Card, Control, ControlHover, SelectedFill }

        // ── Apple visionOS 冷银玻璃色板（冷偏置中性灰 #1C1C1E / 纯白选中态 / Apple 星河蓝 #0A84FF / 影院红 #FF4245）────
        public static Color Window = new Color32(28, 28, 30, 206);
        public static Color Card = new Color32(44, 44, 46, 198);
        public static Color Control = new Color32(58, 58, 60, 188);
        public static Color ControlHover = new Color32(78, 78, 82, 220);
        public static Color Hairline = new Color(1f, 1f, 1f, 0.20f);
        public static Color MistSilver = new Color32(162, 162, 170, 255);
        public static Color TextPrimary = new Color32(255, 255, 255, 255);
        public static Color TextSecondary = new Color32(235, 235, 245, 178);
        public static Color Gold = new Color32(10, 132, 255, 255);
        public static Color GoldText = new Color32(255, 255, 255, 255);
        public static Color Shadow = new Color(0f, 0f, 0f, 0.28f);

        // ── 语义状态色（Apple visionOS：选中态为纯白胶囊 + 深炭字）─────────────────────────────
        public static Color SelectedFill = new Color32(246, 246, 250, 245);
        public static Color SelectedAccent = new Color32(28, 28, 30, 255);
        public static Color Success = new Color32(48, 209, 88, 255);
        public static Color Warning = new Color32(255, 146, 48, 255);
        public static Color Error = new Color32(255, 66, 69, 255);
        public static Color Recording = new Color32(255, 66, 69, 255);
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

        /// <summary>玻璃顶高光色：暗色主题 26%，亮色主题 45%。</summary>
        public static Color GlassHighlightColor =>
            IsDark ? new Color(1f, 1f, 1f, 0.26f) : new Color(1f, 1f, 1f, 0.45f);
    }
}
