// 空间面板外框：给任意 RectTransform 套一层「1px 描边 + 顶部金线」。
//
// 视觉口径来自 V4.0 总纲：暖米白 × 炭黑 × 5% 金。
// 描边只做 1px 硬边，不做圆角、不做投影——3D 空间里圆角和阴影会立刻显得廉价。
//
// 只依赖 UnityEngine / UnityEngine.UI，不引用任何业务类、不读写任何数据，
// 因此可以被 SP01 参数卡、监视器、审片墙、未来任何空间面板复用。
//
// 用法（不改场景，代码里挂）：
//     UiPanelFrame.Attach(panelRect);
//     UiPanelFrame.Attach(panelRect, goldTop: false, thickness: 1f);

using UnityEngine;
using UnityEngine.UI;

namespace ShotField.RuntimeUI.Design
{
    /// <summary>空间面板外框。四条 1px 边线 + 可选顶部金线，全部不吃射线。</summary>
    public static class UiPanelFrame
    {
        /// <summary>四边线颜色：白 10%，刚好在炭黑底上读得出「这是一块板」。</summary>
        public static readonly Color EdgeColor = new Color(1f, 1f, 1f, 0.10f);

        /// <summary>顶部金线：品牌金 55%，只出现在上沿，用来压住标题行。</summary>
        public static readonly Color GoldColor = new Color(1f, 0.83f, 0.45f, 0.55f);

        /// <summary>挂一层外框到目标面板。重复调用会先清掉上一次挂的框。</summary>
        public static GameObject Attach(RectTransform target, bool goldTop = true, float thickness = 1f)
        {
            if (target == null) return null;

            var old = target.Find("PanelFrame");
            if (old != null) Object.Destroy(old.gameObject);

            var root = new GameObject("PanelFrame", typeof(RectTransform));
            var rt = (RectTransform)root.transform;
            rt.SetParent(target, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            rt.SetAsLastSibling();

            // 四边：各自贴一条边，长度铺满，厚度固定。
            Bar(rt, "Top", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 0f), new Vector2(0f, thickness), EdgeColor);
            Bar(rt, "Bottom", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 0f), new Vector2(0f, thickness), EdgeColor);
            Bar(rt, "Left", new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0f), new Vector2(thickness, 0f), EdgeColor);
            Bar(rt, "Right", new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 0f), new Vector2(thickness, 0f), EdgeColor);

            // 顶部金线：压在顶边内侧，比描边粗一点才看得见层次。
            if (goldTop)
                Bar(rt, "Gold", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -thickness), new Vector2(0f, thickness * 1.5f), GoldColor);

            return root;
        }

        /// <summary>一条线：按 anchor 贴边，sizeDelta 只给厚度方向的正值，另一方向由锚点拉伸。</summary>
        private static void Bar(RectTransform parent, string name, Vector2 anchorMin, Vector2 anchorMax,
                                Vector2 offsetMin, Vector2 offsetMax, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;

            var img = go.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
        }
    }
}
