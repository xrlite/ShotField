// 演员近场气泡：指针悬停或视线落到主演身上时，近场浮出「走位 / 动作 / 换人」三枚动作。
// 为什么挂在 SP01Root 而不是演员身上：气泡跟着「当前主演」走，而主演会被换人；
// 自己每帧贴着 Sp01Performance.lead 摆位，换人后自动跟到新主演，不用重挂组件。
// 三项动作都走既有业务链：走位 = Sp01Performance.ApplyAt、动作 = 转向导演、换人 = 切 lead；
// 点击仍由 ACT_CAST_* 走 Sp01CommandMap.Route，与工具条同一条入口。
// 边界：不写护照、不改轨道、不替代对象上下文层（那个只管可见性，不管表演）。

using ByteDance.PICO.SpatialAdapter;
using ByteDance.PICO.SpatialAdapter.Component;
using ShotField.RuntimeUI;
using UnityEngine;
using UnityEngine.UI;

namespace ShotField.SP01
{
    [DisallowMultipleComponent]
    public sealed partial class Sp01CastBubble : MonoBehaviour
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
        Sp01WorldTools _tools;
        Sp01EditDesk _desk;
        Sp01OnSite _site;
        Sp01AssetPanel _assets;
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
            EnsureCastSelectable();

            if (Application.isMobilePlatform) { BuildDevice(); return; }

            var go = new GameObject("ActorBubble", typeof(RectTransform), typeof(Canvas));
            go.transform.SetParent(transform, false);
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = Camera.main;
            canvas.sortingOrder = 3190;
            _root = (RectTransform)go.transform;
            _root.sizeDelta = new Vector2(344f, 200f);
            _root.localScale = Vector3.one * 0.00052f; // ≈0.18m 宽，紧贴微缩演员不遮半屏

            var bg = SpatialUiKit.Surface(_root, "Bg", Vector2.zero, new Vector2(344f, 200f), 24,
                SpatialUiKit.Window, border: true, shadow: true, useGlass: true, role: SpatialUiKit.TokenRole.Window);
            bg.GetComponent<Image>().raycastTarget = false;
            Label("Title", "主演 · 近场", 18f, SpatialUiKit.TextPrimary, new Vector2(-102f, 64f), new Vector2(120f, 26f), TextAnchor.MiddleLeft);
            Label("Sub", (_actor != null ? _actor.name : "主演") + " · 走位 15%", 13f, new Color(0.62f, 0.65f, 0.69f, 1f), new Vector2(-86f, 42f), new Vector2(150f, 20f), TextAnchor.MiddleLeft);
            for (int i = 0; i < 3; i++)
                Chip(kVerbs[i], kIds[i], new Vector2(-104f + i * 104f, -42f));
            SetUiLayer(go);
            _root.gameObject.SetActive(false);
            Bill();
        }

        static void SetUiLayer(GameObject root)
        {
            if (!root) return;
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 5;
        }

        void Chip(string label, string pieceId, Vector2 pos)
        {
            var btn = SpatialUiKit.Button(_root, "Chip_" + pieceId, label, pos, new Vector2(96f, 56f), SpatialUiKit.Emphasis.Secondary, null);
            btn.gameObject.AddComponent<BoxCollider>().size = new Vector3(96f, 56f, 12f);
            btn.gameObject.AddComponent<Sp01Piece>().pieceId = pieceId;
        }



        void Label(string name, string text, float size, Color color, Vector2 pos, Vector2 box, TextAnchor anchor)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(_root, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos; rt.sizeDelta = box;
            var tmp = go.AddComponent<TMPro.TextMeshProUGUI>();
            tmp.text = text; tmp.fontSize = size; tmp.color = color; tmp.raycastTarget = false;
            tmp.alignment = anchor == TextAnchor.MiddleLeft ? TMPro.TextAlignmentOptions.MidlineLeft : TMPro.TextAlignmentOptions.Center;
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
                    _u = Mathf.Repeat(_u + 0.15f, 1f); _perf.ApplyAt(_u); LastNote = $"走位 {_u * 100f:F0}%"; break;
                case "POSE":
                    var d = _head.position - _actor.position; d.y = 0f;
                    if (d.sqrMagnitude > 1e-4f) _actor.rotation = Quaternion.LookRotation(d.normalized, Vector3.up);
                    LastNote = "动作：转向导演"; break;
                case "SWAP":
                    var root = _actor.parent;
                    if (root == null || root.childCount < 2) return LastNote = "换人：只有一位演员";
                    _actor = root.GetChild((_actor.GetSiblingIndex() + 1) % root.childCount);
                    _perf.lead = _actor; EnsureHit(_actor); _perf.ApplyAt(_u); LastNote = "换人：" + _actor.name; break;
                default: return LastNote = "气泡：未识别 " + verb;
            }
            Bill();
            _hoverAt = Time.time;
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
            if (_desk == null) _desk = FindAnyObjectByType<Sp01EditDesk>();
            if (_site == null) _site = FindAnyObjectByType<Sp01OnSite>();
            if (_assets == null) _assets = FindAnyObjectByType<Sp01AssetPanel>();
            var shell = V5.V5StudioShellBridge.Instance;
            bool blocked = (shell && (shell.IsFocusOverlayOpen || shell.ChromeCleared ||
                (shell.Inspector && shell.Inspector.Visible)))
                || Sp01ToolRail.Recording || Sp01Session.Replaying || Sp01ExportBridge.FilmBusy
                || Sp01CaptureIsolation.Suppressed
                || (_desk != null && _desk.IsOpen) || (_site != null && _site.Inside)
                || (_assets != null && _assets.Requested);
            if (blocked)
            {
                if (_root.gameObject.activeSelf) _root.gameObject.SetActive(false);
                return;
            }
            if (_perf != null && _perf.lead != null && _perf.lead != _actor) { _actor = _perf.lead; EnsureHit(_actor); }
            bool hover = Hover();
            if (hover) _hoverAt = Time.time;
            // 选中这位演员时气泡常驻：原先只靠悬停，点一下「走位」演员就走出指针下方，
            // 气泡 0.45 秒后自动收起，另外两枚键再也点不到（2026-12-14 实测）。
            if (_tools == null) _tools = FindAnyObjectByType<Sp01WorldTools>();
            bool selected = _actor != null && _tools != null && _tools.Current != null && _tools.Current.transform == _actor;
            // 0.2.4：移动端 eye_hand 指针常态悬停在演员附近会让气泡常驻，投影压住工具条右侧「构图」按钮
            //（实测命中 Hit_Chip_ACT_CAST_SWAP 而打不开剪辑台）。设备端改为仅选中/固定时显示。
            bool hoverOrRecent = !Application.isMobilePlatform && (hover || Time.time - _hoverAt < 0.45f);
            bool want = Pinned || selected || hoverOrRecent;
            if (_root.gameObject.activeSelf != want) _root.gameObject.SetActive(want);
            if (want) Bill();
        }

        /// <summary>悬停判定：鼠标离主演投影 &lt;110px，或视线射线打中主演本人；都没有时用 18° 紧夹角兜底。</summary>
        bool Hover()
        {
            if (_actor == null) return false;
            var cam = Camera.main;
            var chest = Sp01ShotRig.AimPointOf(_actor, 1.0f);
            if (cam == null || Vector3.Distance(cam.transform.position, chest) > 5f) return false;

            var dev = UnityEngine.InputSystem.InputSystem.GetDevice<SpatialInputDevice>();
            var pointer = dev?.primary;
            var phase = pointer == null ? UnityEngine.InputSystem.TouchPhase.None : pointer.phase.ReadValue();
            if (phase == UnityEngine.InputSystem.TouchPhase.Began ||
                phase == UnityEngine.InputSystem.TouchPhase.Moved ||
                phase == UnityEngine.InputSystem.TouchPhase.Stationary)
            {
                var t0 = SpatialInputSupport.GetTargetObject(pointer.interactionId.ReadValue());
                if (t0 != null && t0.transform.IsChildOf(_actor)) return true;
            }
            var m = UnityEngine.InputSystem.Mouse.current;
            if (m != null)
            {
                var ray = cam.ScreenPointToRay(m.position.ReadValue());
                if (Physics.Raycast(ray, out var hit, 8f, ~0, QueryTriggerInteraction.Ignore)
                    && hit.collider.transform.IsChildOf(_actor)) return true;
            }
            return false;
        }



        /// <summary>贴微缩主演右上方摆位并按身高锚定，避免 1.45m 悬空遮挡主视野。</summary>
        void Bill()
        {
            var cam = Camera.main;
            if (_root == null || _actor == null || cam == null) return;
            var flat = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up);
            flat = flat.sqrMagnitude < 1e-4f ? Vector3.forward : flat.normalized;
            var right = Vector3.Cross(Vector3.up, flat);
            var r = _actor.GetComponentInChildren<Renderer>();
            float h = r != null && r.bounds.size.y > 0.01f ? r.bounds.size.y : 0.12f;
            // 设备端按米建的气泡不靠根缩放出尺寸（原生文字按米给背景），只按身高放大到可读。
            _root.localScale = Application.isMobilePlatform
                ? Vector3.one * Mathf.Clamp(h / 0.178f, 1f, 2.5f)
                : Vector3.one * Mathf.Clamp(h * 0.0042f, 0.00045f, 0.0012f);
            _root.position = Application.isMobilePlatform
                ? _actor.position + Vector3.up * (h + 0.24f) - flat * 0.02f
                : _actor.position + Vector3.up * (h + 0.09f) + right * Mathf.Max(0.14f, h * 0.9f) - flat * 0.04f;
            _root.rotation = Quaternion.LookRotation(_root.position - cam.transform.position, Vector3.up);
        }

        void ResolveActor() => _actor = (_perf != null && _perf.lead != null) ? _perf.lead : Sp01EntityRegistry.FindLeadActor();
    }
}
