using UnityEngine;
using UnityEngine.UI;
using TMPro;
using ShotField.RuntimeUI;
namespace ShotField.SP01
{
    [DefaultExecutionOrder(-20)]
    public sealed class Sp01WorkspaceHost : MonoBehaviour
    {
        public enum Mode { Scene, Overview, Professional, Review, Camera }
        public Mode Current { get; private set; } = Mode.Scene;
        public string LastNote { get; private set; } = "片场";
        public bool Ready { get; private set; }
        public SpatialBlockCard Monitor => _monitor;
        bool SpatialReview => Current == Mode.Review && _reviewBar != null && _reviewBar.Screen != null;
        internal RectTransform MonitorSurface => SpatialReview ? _reviewBar.Screen : _monitor != null ? _monitor.ContentRoot : null;
        internal bool MonitorVisible => MonitorSurface != null && MonitorSurface.gameObject.activeInHierarchy;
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
        bool _cleanReviewApplied;
        bool _reviewHudOverride;
        float _lastReviewStillPlayhead = -1f;
        static readonly string[] ReviewChromeNames =
        {
            "Scrim", "Shot", "Cam", "State", "Hint",
            "Bar_ACT_MON_LIVE", "Bar_ACT_MON_QUAD", "Bar_ACT_MON_TAKE", "Bar_ACT_SEMANTIC", "Bar_WIN_RESIZE"
        };
        void Start()
        {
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
            else _reviewHudOverride = false;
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
                    Open(!SpatialReview, false, false);
                    if (!SpatialReview) Place(_monitor, 1.55f, -0.07f, 0f, 0.00128f);
                    LastNote = "沉浸审片"; break;
                case Mode.Camera:
                    Open(true, false, false); PlaceCameraMonitor(); LastNote = "调机位"; break;
            }
            if (_rail != null) _rail.SetVisible(mode != Mode.Review);
            if (_reviewBar != null) _reviewBar.Show(mode == Mode.Review);
            SyncCleanReview(true);
            _lastReviewStillPlayhead = -1f;
            // The take director presents the first recorded pose, never the pre-review camera.
            if (mode == Mode.Review && !Sp01Session.Replaying && MonitorVisible)
            {
                Sp01MonitorStill.Apply(MonitorSurface);
                _lastReviewStillPlayhead = Sp01Session.Playhead;
            }
            return true;
        }
        internal bool ToggleMonitor()
        {
            bool open = !MonitorVisible;
            if (SpatialReview) _reviewBar.SetSpatialFrame(open);
            else if (_monitor != null) _monitor.SetOpen(open);
            if (open && !Sp01Session.Replaying) Sp01MonitorStill.Apply(MonitorSurface);
            return MonitorVisible;
        }
        public void ToggleReviewHud()
        {
            if (Current != Mode.Review) return;
            _reviewHudOverride = !_reviewHudOverride;
            SyncCleanReview(true);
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
            if (_monitor != null && _monitor.IsOpen && !_monitor.CleanMode)
            {
                if (_camLabel != null) _camLabel.text = Sp01Session.Cam;
                if (_stateLabel != null) _stateLabel.text = Sp01Session.StateLine();
                if (_shotTitle != null) _shotTitle.text = Sp01Session.Shot;
            }
            if (_drawer != null && _drawer.IsOpen && _drawerShot && _drawerCam)
            {
                _drawerShot.text = Sp01Session.Shot;
                _drawerCam.text = Sp01Session.Cam;
            }
            if (Current == Mode.Review && !Sp01Session.Replaying && MonitorVisible)
            {
                bool shouldRefresh = Sp01Session.Playing
                    ? (!Application.isMobilePlatform || Time.frameCount % 6 == 0)
                    : !Mathf.Approximately(_lastReviewStillPlayhead, Sp01Session.Playhead);
                if (shouldRefresh)
                {
                    _lastReviewStillPlayhead = Sp01Session.Playhead;
                    Sp01MonitorStill.Apply(MonitorSurface);
                }
            }
            SyncCleanReview(false);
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
        void SyncCleanReview(bool force)
        {
            if (SpatialReview || _monitor == null || _monitor.ContentRoot == null) return;
            bool clean = Current == Mode.Review && (Sp01Session.Replaying || Sp01Session.Playing) && !_reviewHudOverride;
            if (!force && clean == _cleanReviewApplied) return;
            _cleanReviewApplied = clean;
            _monitor.SetCleanMode(clean);
            var root = _monitor.ContentRoot;
            for (int i = 0; i < ReviewChromeNames.Length; i++)
            {
                var t = root.Find(ReviewChromeNames[i]);
                if (t != null && t.gameObject.activeSelf == clean)
                    t.gameObject.SetActive(!clean);
            }
            if (root.Find("Still") is RectTransform still)
            {
                if (clean)
                {
                    still.anchoredPosition = Vector2.zero;
                    still.sizeDelta = V5.V5ProductionAspectAndDeliver.Fit(_monitor.PixelSize.x, _monitor.PixelSize.y);
                }
                else
                {
                    float w = Mathf.Max(320f, _monitor.PixelSize.x - 44f);
                    float maxH = Mathf.Max(180f, _monitor.PixelSize.y - 118f);
                    still.anchoredPosition = new Vector2(0f, 16f);
                    still.sizeDelta = V5.V5ProductionAspectAndDeliver.Fit(w, maxH);
                }
            }
            if (root.Find("Bed") is RectTransform bed)
            {
                bed.sizeDelta = clean
                    ? new Vector2(_monitor.PixelSize.x, _monitor.PixelSize.y)
                    : new Vector2(756f, 368f);
            }
            if (Application.isMobilePlatform)
                Sp01DeviceStill.SetCleanOverlays(root, clean);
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
        /// <summary>调机位时的监视器摆位：摆在沙盘右侧、与沙盘同高，不压沙盘、不压工具条。
        /// 为什么不用「代理头 + 前向 × 距离 + 上移」：头是俯视沙盘的，沿视线往前摆会落到屏幕顶边被裁
        /// （2026-12-15 Editor 实测：监视器只露出下半截）。改成按沙盘锚点横移，编辑器与设备窗口口径一致，
        /// 再夹进窗口立方体，设备端（窗口模式）才不会被裁掉。</summary>
        void PlaceCameraMonitor()
        {
            var main = Camera.main;
            if (main == null || _monitor == null) return;
            var eye = Sp01UiAnchor.Of(main) ?? main.transform;
            Vector3 fwd = Vector3.ProjectOnPlane(eye.forward, Vector3.up);
            fwd = fwd.sqrMagnitude > 1e-4f ? fwd.normalized : Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            var stage = Sp01Root.Instance != null ? Sp01Root.Instance.Stage : null;
            Vector3 anchor = stage != null ? stage.position : eye.position + fwd * 1.04f;
            Vector3 pos = Sp01UiAnchor.Clamp(anchor + right * 0.72f + Vector3.up * 0.42f, 0.12f);
            _monitor.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(pos - eye.position, eye.up));
            _monitor.transform.localScale = Vector3.one * 0.0008f;
            if (_monitor.Slot != null) { _monitor.Slot.sizeMeters = _monitor.PixelSize * 0.0008f; _monitor.Slot.preferredDistance = 1.5f; }
        }
        void FillMonitor()
        {
            if (_monitor == null || _monitor.ContentRoot == null) return;
            Panel("Bed", _monitor.ContentRoot, new Color(0.043f, 0.047f, 0.055f, 1f), Vector2.zero, new Vector2(756f, 368f));
            Panel("Scrim", _monitor.ContentRoot, new Color(0.02f, 0.022f, 0.026f, 0.72f), new Vector2(0f, -135f), new Vector2(756f, 96f));
            _shotTitle = Label("Shot", _monitor.ContentRoot, Sp01Session.Shot, 22, new Color(0.95f, 0.94f, 0.91f, 1f), -84f);
            _camLabel = Label("Cam", _monitor.ContentRoot, Sp01Session.Cam, 18, new Color(0.72f, 0.75f, 0.79f, 1f), -106f);
            _stateLabel = Label("State", _monitor.ContentRoot, Sp01Session.StateLine(), 18, new Color(0.79f, 0.66f, 0.38f, 1f), -128f);
            Label("Hint", _monitor.ContentRoot, "导演监视器 · 真实机位取景", 17, new Color(0.62f, 0.65f, 0.69f, 1f), 160f);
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
