using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 空间 UI 的「按下即触发」。
    /// 手部射线打 World Space Canvas 时常出现 PointerDown 命中、PointerUp 丢失：
    /// 抬起瞬间命中物已经换人（面板重排 / 射线抖动 / 另一块 canvas 抢走 up），
    /// Button 的 onClick 要求按下与抬起落在同一物体，于是永不触发 ——
    /// 日志里就是「有 Down Tab_4、无点击回执、射线 target=none」。
    /// 这里把动作绑到 PointerDown，并清掉 Button.onClick，避免一次点击跑两遍。
    /// </summary>
    [RequireComponent(typeof(Button))]
    public sealed class PressTrigger : MonoBehaviour, IPointerDownHandler
    {
        private Button _button;
        private System.Action _action;

        public static void Attach(Button button, System.Action action)
        {
            if (button == null || action == null) return;
            var trigger = button.GetComponent<PressTrigger>();
            if (trigger == null) trigger = button.gameObject.AddComponent<PressTrigger>();
            trigger._button = button;
            trigger._action = action;
            button.onClick.RemoveAllListeners();
        }

        private void Awake()
        {
            if (_button == null) _button = GetComponent<Button>();
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (_button != null && !_button.IsInteractable()) return;
            _action?.Invoke();
        }
    }
}
