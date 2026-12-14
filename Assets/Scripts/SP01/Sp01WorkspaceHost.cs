using UnityEngine;
using UnityEngine.UI;
using TMPro;
using ShotField.RuntimeUI;
namespace ShotField.SP01
{
    /// <summary>SP01 工作台骨架：左大纲抽屉 / 中空出沙盘 / 右 16:9 监视器 + 上下文属性，中央默认零遮挡。</summary>
    public sealed class Sp01WorkspaceHost : MonoBehaviour
    {
        public enum Mode { Scene, Overview, Professional, Review }
        public Mode Current { get; private set; } = Mode.Scene;
        public string LastNote { get; private set; } = "片场";
        public bool Ready { get; private set; }
        public SpatialBlockCard Monitor => _monitor;
        public SpatialBlockCard Timeline => _timeline;
        const string MonitorId = "sp01_monitor", TimelineId = "sp01_timeline", DrawerId = "sp01_drawer";
        GameObject _root;
        SpatialBlockCard _monitor, _timeline, _drawer;
        Sp01ReviewBar _reviewBar;
        Sp01ClipInspector _inspector;
        Sp01ToolRail _rail;
        Sp01ShotRig _rig;
        Sp01PointerInput _pointer;
        Sp01Piece _selected;
        Transform _head;
        TMP_Text _stateLabel, _camLabel, _shotTitle, _drawerShot, _drawerCam;
        void Start()
        {
            // 按「窗口内代理头」摆卡：真实头常在 2.4m 窗口立方体之外，直接用头位会把整套
            // 工作台 UI 摆到窗口外，被空间窗口裁掉（用户侧表现为「UI 不见了」）。
            _head = Sp01UiAnchor.Of(Camera.main) ?? (Camera.main != null ? Camera.main.transform : transform);
            Build();
        }
        void Build()
        {
            if (_root != null) return;
            _root = new GameObject("[Sp01Workspace_Root]");
            _root.transform.SetParent(transform, false);
            _monitor = SpatialBlockCard.Create(_root.transform, MonitorId, "导演监视器", new Vector2(800f, 450f), 0, null, _head);
            _timeline = SpatialBlockCard.Create(_root.transform, TimelineId, "多轨时间轴", new Vector2(820f, 500f), 1, null, _head);
            _drawer = SpatialBlockCard.Create(_root.transform, DrawerId, "场景大纲", new Vector2(420f, 560f), 2, null, _head);
            FillMonitor();
            FillDrawer();
            gameObject.AddComponent<Sp01Timeline>().Build(_timeline != null ? _timeline.ContentRoot : null);
            foreach (var c in new[] { _monitor, _timeline, _drawer }) if (c != null) c.SetOpen(false);
            _rail = GetComponent<Sp01ToolRail>();
            _reviewBar = gameObject.AddComponent<Sp01ReviewBar>();
            _reviewBar.Build(transform, _head);
            gameObject.AddComponent<Sp01ObjectContext>();
            gameObject.AddComponent<Sp01WindowOps>().Bind(this);
            gameObject.AddComponent<Sp01OnSite>().Bind(this);
            _inspector = gameObject.AddComponent<Sp01ClipInspector>();
            _inspector.Build(_root.transform, _head);
            Ready = true;
            LastNote = "工作台就绪";
        }
        public bool SetMode(Mode mode)
        {
            if (!Ready) return false;
            if (mode == Mode.Review) Sp01Session.RememberLayout();
            Current = mode;
            Sp01Session.Layout = mode;
            if (_inspector != null && mode != Mode.Professional) _inspector.Show(false);
            switch (mode)
            {
                case Mode.Scene:
                    Open(false, false, false); LastNote = "片场"; break;
                case Mode.Overview:
                    Open(true, false, false); Place(_monitor, 2.05f, -0.62f, 0f, 0.00112f); LastNote = "远场总览"; break;
                case Mode.Professional:
                    Open(true, false, true);
                    Place(_drawer, 1.30f, 0.04f, -24f, 0.00046f);
                    Place(_monitor, 1.30f, 0.26f, 24f, 0.00046f);
                    if (_inspector != null) { _inspector.Place(_head, 1.30f, -0.26f, 24f, 0.00046f); _inspector.Show(true); }
                    LastNote = "专业工作区"; break;
                case Mode.Review:
                    Open(true, false, false); Place(_monitor, 1.60f, -0.70f, 0f, 0.00190f); LastNote = "沉浸审片"; break;
            }
            if (_rail != null) _rail.SetVisible(mode != Mode.Review);
            if (_reviewBar != null) _reviewBar.Show(mode == Mode.Review);
            if (mode == Mode.Review) Sp01MonitorStill.Apply(_monitor.ContentRoot);
            return true;
        }
        public bool ExitReview() => SetMode(Sp01Session.PrevLayout == Mode.Review ? Mode.Scene : Sp01Session.PrevLayout);
        public bool SetMode(string name)
        {
            var k = (name ?? "").Trim().ToLowerInvariant();
            if (k == "scene" || k == "片场") return SetMode(Mode.Scene);
            if (k == "overview" || k == "总览") return SetMode(Mode.Overview);
            if (k == "professional" || k == "专业") return SetMode(Mode.Professional);
            if (k == "review" || k == "审片") return SetMode(Mode.Review);
            return false;
        }
        public bool ToggleTimeline()
        {
            if (_timeline == null) return false;
            bool on = !_timeline.IsOpen;
            _timeline.SetOpen(on);
            if (on) Place(_timeline, 1.55f, -0.72f, 0f, 0.00046f);
            return on;
        }
        void Update()
        {
            if (!Ready) return;
            if (_rig == null) _rig = FindAnyObjectByType<Sp01ShotRig>();
            Sp01Session.SyncFromRig(_rig);
            Sp01Session.Tick(Time.deltaTime);
            if (_camLabel != null) _camLabel.text = Sp01Session.Cam;
            if (_stateLabel != null) _stateLabel.text = Sp01Session.StateLine();
            if (_shotTitle && _drawerShot && _drawerCam) { _shotTitle.text = _drawerShot.text = Sp01Session.Shot; _drawerCam.text = Sp01Session.Cam; }
            FollowSelection();
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb == null) return;
            if (kb.digit1Key.wasPressedThisFrame) SetMode(Mode.Overview);
            else if (kb.digit2Key.wasPressedThisFrame) SetMode(Mode.Professional);
            else if (kb.digit3Key.wasPressedThisFrame) SetMode(Mode.Review);
            else if (kb.digit0Key.wasPressedThisFrame) SetMode(Mode.Scene);
            else if (kb.digit5Key.wasPressedThisFrame) { if (GetComponent<Sp01OnSite>() is { Inside: true } site) site.Exit(); else ToggleTimeline(); }
            else if (kb.digit6Key.wasPressedThisFrame && _drawer != null) _drawer.SetOpen(!_drawer.IsOpen);
        }
        void FollowSelection()
        {
            if (_inspector == null || Current != Mode.Professional) return;
            if (_pointer == null) _pointer = FindAnyObjectByType<Sp01PointerInput>();
            var cur = _pointer != null ? _pointer.Current : null;
            if (cur == _selected) return;
            _selected = cur;
            if (cur != null) _inspector.ShowFor(cur);
        }
        void Open(bool monitor, bool timeline, bool drawer)
        {
            if (_monitor != null) _monitor.SetOpen(monitor);
            if (_timeline != null) _timeline.SetOpen(timeline);
            if (_drawer != null) _drawer.SetOpen(drawer);
        }        void Place(SpatialBlockCard card, float distance, float y, float yawDeg, float scale)
        {
            if (card == null || _head == null) return;
            var eye = Camera.main != null ? Camera.main.transform : _head;
            var center = eye.position + eye.forward * distance;
            var pos = center + eye.right * (Mathf.Tan(yawDeg * Mathf.Deg2Rad) * distance) + Vector3.up * y;
            var look = pos - eye.position;
            if (look.sqrMagnitude < 1e-4f) look = eye.forward;
            card.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look.normalized, Vector3.up));
            card.transform.localScale = Vector3.one * scale;
            card.Slot.sizeMeters = card.PixelSize * scale;
            card.Slot.preferredDistance = distance;
        }
        void FillMonitor()
        {
            if (_monitor == null || _monitor.ContentRoot == null) return;
            Panel("Bed", _monitor.ContentRoot, new Color(0.043f, 0.047f, 0.055f, 1f), Vector2.zero, new Vector2(760f, 420f));
            Panel("Scrim", _monitor.ContentRoot, new Color(0.02f, 0.022f, 0.026f, 0.86f), new Vector2(0f, -150f), new Vector2(760f, 112f));
            _shotTitle = Label("Shot", _monitor.ContentRoot, Sp01Session.Shot, 22, new Color(0.95f, 0.94f, 0.91f, 1f), -92f);
            _camLabel = Label("Cam", _monitor.ContentRoot, Sp01Session.Cam, 18, new Color(0.72f, 0.75f, 0.79f, 1f), -122f);
            _stateLabel = Label("State", _monitor.ContentRoot, Sp01Session.StateLine(), 18, new Color(0.79f, 0.66f, 0.38f, 1f), -148f);
            Label("Hint", _monitor.ContentRoot, "导演监视器 · 真实机位取景", 17, new Color(0.62f, 0.65f, 0.69f, 1f), 176f);
        }
        void FillDrawer()
        {
            if (_drawer == null || _drawer.ContentRoot == null) return;
            int actors = 0, props = 0;
            var all = Sp01EntityRegistry.All;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].kind == Sp01EntityKind.Actor) actors++;
                else if (all[i].kind == Sp01EntityKind.Prop) props++;
            }
            int lights = 0;
            foreach (var l in FindObjectsByType<Light>(FindObjectsInactive.Exclude)) if (l != null && l.enabled) lights++;
            string lead = Sp01EntityRegistry.FindLeadActor()?.name ?? "主演";
            string[] heads = { "当前镜头", "演员", "道具", "当前机位", "启用的灯光" };
            string[] rows = { Sp01Session.Shot, actors > 0 ? actors + " 人 · " + lead : "暂无演员", props + " 件", Sp01Session.Cam, lights + " 盏" };
            for (int i = 0; i < heads.Length; i++)
            {
                float y = 190f - i * 96f;
                Label("Head" + i, _drawer.ContentRoot, heads[i], 17, new Color(0.72f, 0.60f, 0.36f, 1f), y + 32f, TextAlignmentOptions.Left);
                var row = Panel("Row" + i, _drawer.ContentRoot, new Color(0.115f, 0.124f, 0.142f, 1f), new Vector2(0f, y - 4f), new Vector2(372f, 40f));
                var text = Label("T" + i, row, rows[i], 20, new Color(0.90f, 0.89f, 0.86f, 1f), 0f, TextAlignmentOptions.Left);
                if (i == 0) _drawerShot = text; else if (i == 3) _drawerCam = text;
            }
        }
        static RectTransform Panel(string name, RectTransform parent, Color color, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false); var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos; rt.sizeDelta = size;
            var img = go.GetComponent<Image>(); img.color = color; img.raycastTarget = false;
            return rt;
        }
        static TMP_Text Label(string name, RectTransform parent, string text, float size, Color color,
            float y = 0f, TextAlignmentOptions align = TextAlignmentOptions.Center, float x = 0f)
        {
            var go = new GameObject(name, typeof(RectTransform)); go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform; rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(parent.rect.width > 32f ? parent.rect.width - 32f : 388f, size * 2.2f); rt.anchoredPosition = new Vector2(x, y);
            var tmp = go.AddComponent<TextMeshProUGUI>(); tmp.text = text; tmp.fontSize = size; tmp.color = color;
            tmp.alignment = align; tmp.raycastTarget = false; tmp.overflowMode = TextOverflowModes.Ellipsis; tmp.textWrappingMode = TextWrappingModes.NoWrap;
            return tmp;
        }
    }
}
