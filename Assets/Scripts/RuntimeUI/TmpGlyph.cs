using System.Text;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 界面字体是 Static 图集，烘焙时只收了中文与少量符号；剧本原文里的 ★ ② ◎ 这类标记
    /// 会整字被替换成方框。这里在显示前换成字体已有的等价字符，源文本与 PlayerPrefs 一律不动。
    /// </summary>
    internal static class TmpGlyph
    {
        public static string Safe(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            bool dirty = false;
            for (int i = 0; i < text.Length; i++)
            {
                if (Needs(text[i])) { dirty = true; break; }
            }
            if (!dirty) return text;

            var sb = new StringBuilder(text.Length + 8);
            foreach (char ch in text)
            {
                switch (ch)
                {
                    case '\u2605': sb.Append('\u25CF'); break; // ★ → ●
                    case '\u2606': sb.Append('\u25CB'); break; // ☆ → ○
                    case '\u25CE': sb.Append('\u25CB'); break; // ◎ → ○
                    case '\u25C6': sb.Append('\u25A0'); break; // ◆ → ■
                    case '\u25C7': sb.Append('\u25A1'); break; // ◇ → □
                    case '\u2713': sb.Append('\u2713'); break;
                    default:
                        if (ch >= '\u2460' && ch <= '\u2473') // ①..⑳ → (1)..(20)
                            sb.Append('(').Append(ch - '\u2460' + 1).Append(')');
                        else
                            sb.Append(ch);
                        break;
                }
            }
            return sb.ToString();
        }

        private static bool Needs(char ch) =>
            ch == '\u2605' || ch == '\u2606' || ch == '\u25CE' ||
            ch == '\u25C6' || ch == '\u25C7' ||
            (ch >= '\u2460' && ch <= '\u2473');
    }
}
