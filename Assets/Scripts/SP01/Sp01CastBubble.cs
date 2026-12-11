// 演员近场气泡：指针悬停或视线落到主演身上时，近场浮出「走位 / 动作 / 换人」三枚动作。
// 为什么挂在 SP01Root 而不是演员身上：气泡跟着「当前主演」走，而主演会被换人；
// 自己每帧贴着 Sp01Performance.lead 摆位，换人后自动跟到新主演，不用重挂组件。
// 三项动作都走既有业务链：走位 = Sp01Performance.ApplyAt、动作 = 转向导演、换人 = 切 lead；
// 点击仍由 ACT_CAST_* 走 Sp01CommandMap.Route，与工具条同一条入口。
// 边界：不写护照、不改轨道、不替代对象上下文层（那个只管可见性，不管表演）。

using ShotField.RuntimeUI;
using UnityEngine;
using UnityEngine.UI;

namespace ShotField.SP01
{
    [DisallowMultipleComponent]
    public sealed class Sp01CastBubble : MonoBehaviour
    {
        public string LastNote { get; private set; } = "气泡：收起";
        public bool Visible => _root != null && _root.gameObject.activeSelf;
        public string Actor => _actor != null ? _actor.name : "";
        /// <summary>选定态：被点开就常驻，悬停走开也不收；再 Show(false) 才收。</summary>
        public bool Pinned { get; private set; }

        static readonly string[] kVerbs = { "走位", "动作", "换人" };
        static readonly string[] kIds = { "ACT_CAST_MOVE", "ACT_CAST_POSE", "ACT_CAST_SWAP" };

        RectTransform _root;
        Sp01Performance _perf;
        Transform _head;
        Transform _actor;
        float _u = 0.15f;
        float _hoverAt = -99f;

        void Start() { Ensure(); }

        public void Ensure()
        {
            if (_root != null) return;
            _perf = FindAnyObjectByType<Sp01Performance>();
            _head = Camera.main != null ? Camera.main.transform : transform;
            ResolveActor();
            if (_actor == null) return;
            EnsureHit(_actor);

            var go = new GameObject("ActorBubble", typeof(RectTransform), typeof(Canvas));
            go.transform.SetParent(transform, false);
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = Camera.main;
            canvas.sortingOrder = 3300;
            _root = (RectTransform)go.transform;
            _root.sizeDelta = new Vector2(344f, 200f);
            _root.localScale = Vector3.one * 0.0009f; // ≈0.31m 宽，近场不挡脸

            var bg = SpatialUiKit.Surface(_root, "Bg", Vector2.zero, new Vector2(344f, 200f), 24,
                SpatialUiKit.Window, border: true, shadow: true, useGlass: true, role: SpatialUiKit.TokenRole.Window);
            bg.GetComponent<Image>().raycastTarget = false;
            Label("Title", "主演 · 近场", 18f, SpatialUiKit.TextPrimary, new Vector2(-102f, 64f), new Vector2(120f, 26f), TextAnchor.MiddleLeft);
            Label("Sub", "绿衣演员 · 走位 15%", 13f, new Color(0.62f, 0.65f, 0.69f, 1f), new Vector2(-86f, 42f), new Vector2(150f, 20f), TextAnchor.MiddleLeft);
            for (int i = 0; i < 3; i++)
                Chip(kVerbs[i], kIds[i], new Vector2(-104f + i * 104f, -42f));
            _root.gameObject.SetActive(false);
            Bill();
        }

        void Chip(string label, string pieceId, Vector2 pos)
        {
            var btn = SpatialUiKit.Button(_root, "Chip_" + pieceId, label, pos, new Vector2(96f, 56f),
                SpatialUiKit.Emphasis.Secondary, null);
            var go = btn.gameObject;
            go.AddComponent<BoxCollider>().size = new Vector3(96f, 56f, 12f);
            go.AddComponent<Sp01Piece>().pieceId = pieceId;
        }

        void Label(string name, string text, float size, Color color, Vector2 pos, Vector2 box, TextAnchor anchor)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(_root, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = box;
            var tmp = go.AddComponent<TMPro.TextMeshProUGUI>();
            tmp.text = text; tmp.fontSize = size; tmp.color = color;
            tmp.alignment = anchor == TextAnchor.MiddleLeft
                ? TMPro.TextAlignmentOptions.MidlineLeft : TMPro.TextAlignmentOptions.Center;
            tmp.raycastTarget = false;
        }

        /// <summary>气泡三项动作。verb 取 MOVE / POSE / SWAP（来自 ACT_CAST_* 的短名）。</summary>
        public string Act(string verb)
        {
            Ensure();
            if (_actor == null || _perf == null) return LastNote = "气泡：无主演";
            var v = (verb ?? "").Trim().ToUpperInvariant();
            switch (v)
            {
                case "MOVE":
                    // 沿表演路径走一格：ApplyAt 会同步摆位、朝向与步态，其他演员转头看他。
                    _u = Mathf.Repeat(_u + 0.15f, 1f);
                    _perf.ApplyAt(_u);
                    LastNote = $"走位 {_u * 100f:F0}%";
                    break;
                case "POSE":
                    // 动作 = 转向导演（视线给到镜头外的人），只改朝向，不改位置。
                    var d = _head.position - _actor.position;
                    d.y = 0f;
                    if (d.sqrMagnitude > 1e-4f) _actor.rotation = Quaternion.LookRotation(d.normalized, Vector3.up);
                    LastNote = "动作：转向导演";
                    break;
                case "SWAP":
                    var root = _actor.parent;
                    if (root == null || root.childCount < 2) return LastNote = "换人：只有一位演员";
                    int next = (_actor.GetSiblingIndex() + 1) % root.childCount;
                    _actor = root.GetChild(next);
                    if (_perf != null) _perf.lead = _actor;
                    EnsureHit(_actor);
                    _perf.ApplyAt(_u);
                    LastNote = "换人：" + _actor.name;
                    break;
                default:
                    return LastNote = "气泡：未识别 " + verb;
            }
            Bill();
            return LastNote;
        }

        public void Show(bool on)
        {
            Ensure();
            if (_root == null) return;
            Pinned = on;
            _root.gameObject.SetActive(on);
            if (on) { _hoverAt = Time.time; Bill(); LastNote = "气泡：展开"; }
            else LastNote = "气泡：收起";
        }

        void LateUpdate()
        {
            if (_root == null) return;
            if (_perf != null && _perf.lead != null && _perf.lead != _actor) { _actor = _perf.lead; EnsureHit(_actor); }
            bool hover = Hover();
            if (hover) _hoverAt = Time.time;
            bool want = Pinned || hover || Time.time - _hoverAt < 0.45f;
            if (_root.gameObject.activeSelf != want) _root.gameObject.SetActive(want);
            if (want) Bill();
        }

        /// <summary>悬停判定：鼠标离主演投影 &lt;110px，或视线射线打中主演本人；都没有时用 18° 紧夹角兜底。</summary>
        bool Hover()
        {
            if (_actor == null) return false;
            var cam = Camera.main;
            if (cam == null) return false;
            var chest = _actor.position + Vector3.up * 1.2f;
            if (Vector3.Distance(cam.transform.position, chest) > 5f) return false;

            var m = UnityEngine.InputSystem.Mouse.current;
            if (m != null)
            {
                var sp = cam.WorldToScreenPoint(chest);
                if (sp.z > 0f && Vector2.Distance(new Vector2(sp.x, sp.y), m.position.ReadValue()) < 110f) return true;
            }
            // 视线判定必须打中主演本体才算「看着演员」：只比夹角会把整张台面都当命中。
            if (Physics.Raycast(cam.transform.position, cam.transform.forward, out var hit, 5f, ~0, QueryTriggerInteraction.Ignore)
                && hit.collider.transform.IsChildOf(_actor)) return true;
            // 兜底：主演没挂碰撞体（或有卡片挡在前面）时，用一个更紧的夹角，宁可不弹也不乱弹。
            return Vector3.Angle(cam.transform.forward, chest - cam.transform.position) < 18f;
        }

        /// <summary>主演身上必须有个可被射线打到的体，否则「看着演员」永远命中不到。</summary>
        static void EnsureHit(Transform a)
        {
            if (a == null || a.GetComponentInChildren<Collider>() != null) return;
            var box = a.gameObject.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, 1.05f, 0f);
            box.size = new Vector3(0.5f, 1.9f, 0.4f);
        }

        /// <summary>贴主演右前方摆位并朝向导演，避免挡脸也避免看到背面。</summary>
        void Bill()
        {
            if (_root == null || _actor == null) return;
            var cam = Camera.main;
            if (cam == null) return;
            var flat = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up);
            if (flat.sqrMagnitude < 1e-4f) flat = Vector3.forward;
            flat.Normalize();
            var right = Vector3.Cross(Vector3.up, flat);
            _root.position = _actor.position + Vector3.up * 1.45f + right * 0.34f - flat * 0.08f;
            _root.rotation = Quaternion.LookRotation(_root.position - cam.transform.position, Vector3.up);
        }

        void ResolveActor()
        {
            if (_perf != null && _perf.lead != null) { _actor = _perf.lead; return; }
            var go = GameObject.Find("Stage/SP01Cast/Cast_Red_Protagonist");
            if (go != null) _actor = go.transform;
        }
    }
}
