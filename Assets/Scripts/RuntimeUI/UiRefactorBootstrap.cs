using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using TMPro;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// UI 重构统一装配：把所有 XRSimpleInteractable 的 hover/press 反馈收敛到
    /// 唯一的 <see cref="SpatialHoverEffect"/>，替代此前"一屏一个曲线"的做法。
    ///
    /// 走 RuntimeInitializeOnLoadMethod 而不是改场景：
    /// 1. 零场景写入，不与 .unity 合并冲突；
    /// 2. 幂等，已挂的组件不覆盖调过的参数；
    /// 3. 换场景、换宿主都自动生效。
    /// </summary>
    public static class UiRefactorBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Apply()
        {
            if (ShotField.Core.SpatialSceneGate.IsSpatialScene()) return;
            var interactables = Object.FindObjectsByType<XRSimpleInteractable>(
                FindObjectsInactive.Include);

            int added = 0;
            for (int i = 0; i < interactables.Length; i++)
            {
                var host = interactables[i];
                if (host == null || host.GetComponent<SpatialHoverEffect>() != null) continue;
                // 同一个按钮可能同时带 uGUI Button 与 XRSimpleInteractable，
                // 且 Card/Capsule 已显式挂过 UguiHoverEffect。两套都写 localScale 会互相打架。
                if (host.GetComponent<UguiHoverEffect>() != null) continue;
                host.gameObject.AddComponent<SpatialHoverEffect>();
                added++;
            }

            // uGUI Button 走 EventSystem 指针事件，不吃 XRI 的 hover 事件。
            // 首屏操作卡的「知道了」就是 Button，只覆盖 XRI 会让它完全没有手感。
            var buttons = Object.FindObjectsByType<Button>(
                FindObjectsInactive.Include);
            int uiAdded = 0;
            for (int i = 0; i < buttons.Length; i++)
            {
                var host = buttons[i];
                if (host == null || host.GetComponent<SpatialHoverEffect>() != null) continue;
                if (host.GetComponent<UguiHoverEffect>() != null) continue;
                host.gameObject.AddComponent<UguiHoverEffect>();
                uiAdded++;
            }

            Debug.Log("[UiRefactorBootstrap] XRSimpleInteractable=" + interactables.Length +
                      "，新挂统一 hover 反馈=" + added + "；uGUI Button=" + buttons.Length +
                      "，新挂=" + uiAdded + "（已存在的不覆盖）。");

            SetWorldUiCaptureLayer();
            NormalizeFontFloor();
        }

        private static void SetWorldUiCaptureLayer()
        {
            int layer = LayerMask.NameToLayer("UI");
            foreach (var canvas in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include))
                if (canvas.renderMode == RenderMode.WorldSpace) canvas.gameObject.layer = layer;
        }

        /// <summary>
        /// 字号下限规范化：工作台等面板的标签是场景序列化对象（fontSize 烤进 .unity），
        /// 不经过 RuntimeUiFactory 的运行时钳制。此处在 Play 启动统一把 &lt;16 的 UI 文本抬到 16，
        /// 零场景写入、幂等，满足 V4.0 最小可读字号。
        /// </summary>
        private static void NormalizeFontFloor()
        {
            const int floor = RuntimeUiFactory.MinReadableFontSize;
            int bumped = 0;
            foreach (var t in Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Include))
            {
                if (t == null || t.fontSize >= floor) continue;
                t.fontSize = floor; bumped++;
            }
            foreach (var t in Object.FindObjectsByType<Text>(FindObjectsInactive.Include))
            {
                if (t == null || t.fontSize >= floor) continue;
                t.fontSize = floor; bumped++;
            }
            Debug.Log("[UiRefactorBootstrap] 字号下限规范化：抬到 " + floor + "px 的文本=" + bumped);
        }
    }
}
