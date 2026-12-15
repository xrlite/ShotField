// §07 四类窗口操作的可执行实现：移动 / 距离无关缩放 / 主动改尺寸 / 布局切换。
// 为什么要拆成四条而不是一个「改 Transform」：施工令明令禁止「只改 Transform Scale 冒充响应式布局」。
//   WIN_MOVE   —— 整块平移，尺寸与字号都不动。
//   WIN_SCALE  —— 只改窗口与人的距离（Slot.preferredDistance），字号保持不变，这是 PICO 距离无关缩放的语义。
//   WIN_RESIZE —— 用户主动放大窗口本体（scale + 像素尺寸一起走），内容随之重排。
//   WIN_LAYOUT —— 换布局：只换摆位与可见性，不碰上面三种几何量。
// 边界：只作用于导演监视器这一张卡做示范，不改项目状态、不动其它卡的位置。

using ShotField.RuntimeUI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ShotField.SP01
{
    [DisallowMultipleComponent]
    public sealed class Sp01WindowOps : MonoBehaviour
    {
        public string LastNote { get; private set; } = "idle";

        private Sp01WorkspaceHost _host;
        private bool _expanded;

        public void Bind(Sp01WorkspaceHost host) { _host = host; WireAllCards(); }

        private void Start() => WireAllCards();

        void WireAllCards()
        {
            foreach (var c in Object.FindObjectsByType<SpatialBlockCard>(FindObjectsInactive.Include))
                if (c != null && c.CardId != null && c.CardId.StartsWith("sp01_")) WireCard(c);
            if (_host?.Monitor != null)
            {
                BuildMonitorBar(_host.Monitor.ContentRoot);
                _host.Monitor.Resized -= OnMonitorResized;
                _host.Monitor.Resized += OnMonitorResized;
            }
        }

        void WireCard(SpatialBlockCard card)
        {
            if (card == null) return;
            card.OnRecenterFallback -= RecenterCard;
            card.OnRecenterFallback += RecenterCard;
            var band = card.transform.Find("GripBand");
            if (band == null) return;
            AddRayTarget(band.Find("RecenterCardBtn"), "WIN_RECENTER_" + card.CardId, new Vector3(88f, 44f, 12f));
            AddRayTarget(band.Find("CloseCardBtn"), "WIN_CLOSE_" + card.CardId, new Vector3(88f, 44f, 12f));
        }

        void BuildMonitorBar(RectTransform root)
        {
            if (root == null || root.Find("Bar_ACT_MON_LIVE") != null) return;
            string[] lbl = { "实时", "四分屏", "对比", "语义色", "尺寸" };
            string[] ids = { "ACT_MON_LIVE", "ACT_MON_QUAD", "ACT_MON_TAKE", "ACT_SEMANTIC", "WIN_RESIZE" };
            for (int i = 0; i < ids.Length; i++)
            {
                var go = new GameObject("Bar_" + ids[i], typeof(RectTransform), typeof(Image));
                go.transform.SetParent(root, false);
                var rt = (RectTransform)go.transform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = new Vector2(-240f + i * 120f, -176f);
                rt.sizeDelta = new Vector2(106f, 34f);
                var img = go.GetComponent<Image>(); img.color = new Color(0.11f, 0.12f, 0.14f, 0.96f); img.raycastTarget = false;
                go.AddComponent<BoxCollider>().size = new Vector3(106f, 34f, 10f);
                go.AddComponent<Sp01Piece>().pieceId = ids[i];
                var tg = new GameObject("L", typeof(RectTransform)); tg.transform.SetParent(rt, false);
                var tr = (RectTransform)tg.transform; tr.sizeDelta = new Vector2(100f, 28f);
                var tmp = tg.AddComponent<TextMeshProUGUI>();
                tmp.text = lbl[i]; tmp.fontSize = 14f; tmp.color = new Color(0.95f, 0.94f, 0.91f, 1f);
                tmp.alignment = TextAlignmentOptions.Center; tmp.raycastTarget = false;
            }
            OnMonitorResized(_host.Monitor.PixelSize);
        }

        void OnMonitorResized(Vector2 size)
        {
            if (_host == null || _host.Monitor == null) return;
            var root = _host.Monitor.ContentRoot;
            // 16:9 锁定：高度由宽度反算，像素尺寸再变也不拉画面、不压字（旧版 h=size.y-128 会随卡片高度跑偏）。
            float w = Mathf.Max(320f, size.x - 44f);
            float h = w * 9f / 16f;
            if (root.Find("MonitorDeck") is RectTransform deck) { deck.anchoredPosition = new Vector2(0f, 22f); deck.localScale = new Vector3(w / 716f, h / 426f, 1f); }
            if (root.Find("Still") is RectTransform still) { still.anchoredPosition = new Vector2(0f, 22f); still.sizeDelta = new Vector2(w, h); }
            float barY = -(size.y - 80f) * 0.5f + 19f;
            foreach (var id in new[] { "ACT_MON_LIVE", "ACT_MON_QUAD", "ACT_MON_TAKE", "ACT_SEMANTIC", "WIN_RESIZE" })
                if (root.Find("Bar_" + id) is RectTransform br) { br.anchoredPosition = new Vector2(br.anchoredPosition.x, barY); br.SetAsLastSibling(); }
        }

        static void AddRayTarget(Transform t, string id, Vector3 size)
        {
            if (t == null) return;
            if (t.GetComponent<BoxCollider>() == null) t.gameObject.AddComponent<BoxCollider>().size = size;
            var p = t.GetComponent<Sp01Piece>() ?? t.gameObject.AddComponent<Sp01Piece>();
            p.pieceId = id;
        }

        void RecenterCard(SpatialBlockCard card)
        {
            if (_host == null || card == null) return;
            _host.SetMode(_host.Current);
            LastNote = "窗口归位：" + card.Title;
        }

        public bool Handle(string actionId)
        {
            if (!string.IsNullOrEmpty(actionId))
            {
                if (actionId.StartsWith("WIN_CLOSE_"))
                {
                    var card = FindCard(actionId.Substring(10));
                    if (card != null) { card.SetOpen(false); LastNote = "收起：" + card.Title; return true; }
                }
                if (actionId.StartsWith("WIN_RECENTER_"))
                {
                    var card = FindCard(actionId.Substring(13));
                    if (card != null) { RecenterCard(card); return true; }
                }
            }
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

        SpatialBlockCard FindCard(string cardId)
        {
            foreach (var c in Object.FindObjectsByType<SpatialBlockCard>(FindObjectsInactive.Include))
                if (c != null && c.CardId == cardId) return c;
            return null;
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

        /// <summary>主动改尺寸：改物理 PixelSize 并触发内容重排，禁用 Transform 等比缩放冒充。</summary>
        public bool Resize()
        {
            var card = _host != null ? _host.Monitor : null;
            if (card == null) return false;
            _expanded = !_expanded;
            // 两档都锁 16:9：16:9 监视器画面按宽度换高度，缩放后不出现拉长/压扁。
            Vector2 next = _expanded ? new Vector2(960f, 540f) : new Vector2(800f, 450f);
            card.SetSize(next);
            LastNote = $"主动改尺寸：{(int)next.x}x{(int)next.y}（16:9），内容重排";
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
