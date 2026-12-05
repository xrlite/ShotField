using System;
using System.Collections.Generic;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 导演面板内二级层的返回栈（「更多」「设置」这类收纳层）。
    /// 只登记「怎么判断还开着 / 怎么关」，不持有任何创作数据；退层时从最近打开的一层开始关。
    /// 没有任何二级层开着时返回 false，由调用方决定下一步（关面板）。
    /// </summary>
    public static class DockBackLayer
    {
        private static readonly List<(Func<bool> isOpen, Action close)> Layers = new List<(Func<bool>, Action)>();

        public static void Register(Func<bool> isOpen, Action close)
        {
            if (isOpen == null || close == null) return;
            Layers.Add((isOpen, close));
        }

        /// <summary>关掉最近打开且仍开着的二级层；没有则返回 false。</summary>
        public static bool CloseTopmost()
        {
            for (int i = Layers.Count - 1; i >= 0; i--)
            {
                if (Layers[i].isOpen != null && !Layers[i].isOpen()) continue;
                Layers[i].close?.Invoke();
                return true;
            }
            return false;
        }
    }
}
