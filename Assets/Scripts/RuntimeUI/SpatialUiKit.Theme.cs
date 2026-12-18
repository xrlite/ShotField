using System;
using UnityEngine;
using UnityEngine.UI;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 空间 UI 的明/暗自适应（2026-12-06 空间艺术指导专项）。
    ///
    /// 思路照 Apple Liquid Glass 的「功能层」口径：材质只换底色明度，不动品牌色与语义色。
    /// 暗环境（Forge / Command / Horizon）用深石墨，亮环境（Daylight / Dune / Grove）用雾银白，
    /// 保证文字与背景的对比度在两种环境下都成立。
    ///
    /// 已存在的界面不会自动重建，所以 ApplyMode 会把「颜色等于旧令牌值」的 Image / 文本
    /// 就地换成新值；其余按令牌创建的面板在下次创建时自然取到新值。
    /// </summary>
    public static partial class SpatialUiKit
    {
        public static bool IsDark { get; private set; } = true;
        public static event Action TokensChanged;

        private static bool _hooked;
        private static bool _applied;

        public static void ApplyMode(bool dark)
        {
            if (_applied && IsDark == dark) return;
            var old = new[] { Window, Card, Control, ControlHover, TextPrimary, TextSecondary, SelectedFill, Hairline };
            IsDark = dark;
            Window = dark ? new Color32(20, 20, 23, 224) : new Color32(244, 245, 248, 224);
            Card = dark ? new Color32(32, 32, 36, 218) : new Color32(232, 234, 238, 220);
            Control = dark ? new Color32(48, 48, 54, 212) : new Color32(216, 220, 226, 228);
            ControlHover = dark ? new Color32(68, 68, 76, 232) : new Color32(200, 206, 214, 240);
            TextPrimary = dark ? new Color32(245, 245, 247, 255) : new Color32(28, 28, 30, 255);
            TextSecondary = dark ? new Color32(168, 168, 178, 255) : new Color32(92, 98, 108, 255);
            SelectedFill = dark ? new Color32(245, 245, 247, 246) : new Color32(28, 28, 30, 245);
            SelectedAccent = dark ? new Color32(20, 20, 23, 255) : new Color32(255, 255, 255, 255);
            Hairline = dark ? new Color(1f, 1f, 1f, 0.20f) : new Color(0.18f, 0.20f, 0.24f, 0.18f);
            _applied = true;
            RefreshExisting(old);
            TokensChanged?.Invoke();
        }

        private static void RefreshExisting(Color[] old)
        {
            var now = new[] { Window, Card, Control, ControlHover, TextPrimary, TextSecondary, SelectedFill, Hairline };
            // 先改文字（此时面板与玻璃容器还是旧色），再更新表面与玻璃材质。
            foreach (var txt in UnityEngine.Object.FindObjectsByType<TMPro.TMP_Text>(FindObjectsInactive.Include))
            {
                var c = txt.color;
                bool done = false;
                for (int i = 0; i < old.Length; i++)
                    if (Near(c, old[i])) { txt.color = now[i]; done = true; break; }
                if (done || !OnPanel(txt.transform, old)) continue;
                bool nearWhite = c.r > 0.85f && c.g > 0.85f && c.b > 0.85f;
                bool nearBlack = c.r < 0.2f && c.g < 0.2f && c.b < 0.2f;
                if (nearWhite && !IsDark) txt.color = TextPrimary;
                else if (nearBlack && IsDark) txt.color = TextPrimary;
            }
            var border = GlassBorderColor;
            var highlight = GlassHighlightColor;
            foreach (var binder in UnityEngine.Object.FindObjectsByType<SpatialGlassBinder>(FindObjectsInactive.Include))
            {
                Color next = ResolveRoleColor(binder.Role, binder.BaseColor, old, now);
                binder.ApplyTheme(next, border, highlight);
            }
            foreach (var img in UnityEngine.Object.FindObjectsByType<Image>(FindObjectsInactive.Include))
            {
                if (img.GetComponent<SpatialGlassBinder>() != null) continue;
                var c = img.color;
                for (int i = 0; i < old.Length; i++)
                    if (Near(c, old[i])) { img.color = now[i]; break; }
            }
        }

        private static TokenRole ResolveRole(Color color)
        {
            if (Near(color, Window)) return TokenRole.Window;
            if (Near(color, Card)) return TokenRole.Card;
            if (Near(color, Control)) return TokenRole.Control;
            if (Near(color, ControlHover)) return TokenRole.ControlHover;
            if (Near(color, SelectedFill)) return TokenRole.SelectedFill;
            return TokenRole.Custom;
        }

        private static Color ResolveRoleColor(TokenRole role, Color current, Color[] old, Color[] now)
        {
            switch (role)
            {
                case TokenRole.Window: return Window;
                case TokenRole.Card: return Card;
                case TokenRole.Control: return Control;
                case TokenRole.ControlHover: return ControlHover;
                case TokenRole.SelectedFill: return SelectedFill;
                default:
                    for (int i = 0; i < old.Length; i++)
                        if (Near(current, old[i])) return now[i];
                    return current;
            }
        }

        private static bool OnPanel(Transform t, Color[] old)
        {
            for (var p = t.parent; p != null; p = p.parent)
            {
                var binder = p.GetComponent<SpatialGlassBinder>();
                if (binder != null)
                {
                    if (binder.Role == TokenRole.Window || binder.Role == TokenRole.Card ||
                        binder.Role == TokenRole.Control || binder.Role == TokenRole.ControlHover ||
                        binder.Role == TokenRole.SelectedFill) return true;
                    for (int i = 0; i < 4; i++)
                        if (Near(binder.BaseColor, old[i])) return true;
                }
                var img = p.GetComponent<Image>();
                if (img == null) continue;
                var c = img.color;
                for (int i = 0; i < 4; i++)
                    if (Near(c, old[i])) return true;
            }
            return false;
        }

        private static bool Near(Color a, Color b)
        {
            return Mathf.Abs(a.r - b.r) < 0.03f && Mathf.Abs(a.g - b.g) < 0.03f
                && Mathf.Abs(a.b - b.b) < 0.03f && Mathf.Abs(a.a - b.a) < 0.03f;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void HookStudio()
        {
            if (ShotField.Core.SpatialSceneGate.IsSpatialScene()) return;
            if (_hooked) return;
            _hooked = true;
            ShotField.Studio.StudioEnvironment.Changed += t => { if (t != null) ApplyMode(t.IsDark); };
            var env = ShotField.Studio.StudioEnvironment.Instance;
            if (env != null && env.Current != null) ApplyMode(env.Current.IsDark);
        }
    }
}
