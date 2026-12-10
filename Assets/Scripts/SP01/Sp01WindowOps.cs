// §07 四类窗口操作的可执行实现：移动 / 距离无关缩放 / 主动改尺寸 / 布局切换。
// 为什么要拆成四条而不是一个「改 Transform」：施工令明令禁止「只改 Transform Scale 冒充响应式布局」。
//   WIN_MOVE   —— 整块平移，尺寸与字号都不动。
//   WIN_SCALE  —— 只改窗口与人的距离（Slot.preferredDistance），字号保持不变，这是 PICO 距离无关缩放的语义。
//   WIN_RESIZE —— 用户主动放大窗口本体（scale + 像素尺寸一起走），内容随之重排。
//   WIN_LAYOUT —— 换布局：只换摆位与可见性，不碰上面三种几何量。
// 边界：只作用于导演监视器这一张卡做示范，不改项目状态、不动其它卡的位置。

using UnityEngine;

namespace ShotField.SP01
{
    [DisallowMultipleComponent]
    public sealed class Sp01WindowOps : MonoBehaviour
    {
        public string LastNote { get; private set; } = "idle";

        private Sp01WorkspaceHost _host;

        public void Bind(Sp01WorkspaceHost host) { _host = host; }

        public bool Handle(string actionId)
        {
            switch (actionId)
            {
                case "WIN_MOVE": return Move();
                case "WIN_SCALE": return ScaleIndependent();
                case "WIN_RESIZE": return Resize();
                case "WIN_LAYOUT": return LayoutSwitch();
            }
            LastNote = "窗口：未识别 " + actionId;
            return false;
        }

        public bool Move()
        {
            var card = _host != null ? _host.Monitor : null;
            if (card == null) return false;
            card.transform.position += card.transform.right * 0.06f;
            LastNote = "窗口移动：整块右移 6cm，字号与尺寸不变";
            return true;
        }

        /// <summary>距离无关缩放：窗口离人更远，但内容不缩水（改 Slot 距离，不改 scale）。</summary>
        public bool ScaleIndependent()
        {
            var card = _host != null ? _host.Monitor : null;
            if (card == null || card.Slot == null) return false;
            float d = Mathf.Clamp(card.Slot.preferredDistance + 0.20f, 0.8f, 3.2f);
            card.Slot.preferredDistance = d;
            LastNote = "距离无关缩放：推到 " + d.ToString("F2") + "m，字号不变";
            return true;
        }

        /// <summary>主动改尺寸：窗口本体真的变大，内容按新尺寸重排。</summary>
        public bool Resize()
        {
            var card = _host != null ? _host.Monitor : null;
            if (card == null) return false;
            var s = card.transform.localScale * 1.08f;
            card.transform.localScale = s;
            if (card.Slot != null) card.Slot.sizeMeters = card.PixelSize * s.x;
            LastNote = "主动改尺寸：窗口放大 8%，内容随尺寸重排";
            return true;
        }

        /// <summary>布局切换：只换状态与摆位，几何量原样保留。</summary>
        public bool LayoutSwitch()
        {
            if (_host == null) return false;
            var next = _host.Current == Sp01WorkspaceHost.Mode.Overview
                ? Sp01WorkspaceHost.Mode.Professional
                : Sp01WorkspaceHost.Mode.Overview;
            _host.SetMode(next);
            LastNote = "布局切换：→" + _host.LastNote;
            return true;
        }

        /// <summary>四类操作各自一个直连键，便于无真机时逐条验证差异；业务入口仍是同一条 Handle。</summary>
        private void Update()
        {
            if (_host == null) return;
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb == null) return;
            if (kb.f1Key.wasPressedThisFrame) Handle("WIN_MOVE");
            else if (kb.f2Key.wasPressedThisFrame) Handle("WIN_SCALE");
            else if (kb.f3Key.wasPressedThisFrame) Handle("WIN_RESIZE");
            else if (kb.f4Key.wasPressedThisFrame) Handle("WIN_LAYOUT");
        }
    }
}
