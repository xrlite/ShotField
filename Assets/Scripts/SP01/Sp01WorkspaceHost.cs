using UnityEngine;
using UnityEngine.UI;
using TMPro;
using ShotField.RuntimeUI;

namespace ShotField.SP01
{
    /// <summary>SP01 空间工作台骨架：复用 SpatialBlockCard 承载总览/专业/审片/片场四态，不新建窗口框架。</summary>
    public sealed class Sp01WorkspaceHost : MonoBehaviour
    {
        public enum Mode { Scene, Overview, Professional, Review }

        public Mode Current { get; private set; } = Mode.Scene;
        public string LastNote { get; private set; } = "片场";
        public bool Ready { get; private set; }
        /// <summary>导演监视器卡：§07 四类窗口操作与 §06 布局都以它为示范对象。</summary>
        public SpatialBlockCard Monitor => _monitor;
        /// <summary>五轨时间轴卡：Sp01Timeline 挂在上面自己追播放头。</summary>
        public SpatialBlockCard Timeline => _timeline;

        private const string MonitorId = "sp01_monitor";
        private const string TimelineId = "sp01_timeline";
        private const string DrawerId = "sp01_drawer";

        private GameObject _root;
        private SpatialBlockCard _monitor, _timeline, _drawer;
        private Sp01ReviewBar _reviewBar;
        private Sp01ClipInspector _inspector;
        private Sp01ToolRail _rail;
        private Sp01ShotRig _rig;
        private Transform _head;
        private TMP_Text _stateLabel, _camLabel;

        private void Start()
        {
            _head = Camera.main != null ? Camera.main.transform : transform;
            Build();
        }

        private void Build()
        {
            if (_root != null) return;
            _root = new GameObject("[Sp01Workspace_Root]");
            _root.transform.SetParent(transform, false);
            _monitor = SpatialBlockCard.Create(_root.transform, MonitorId, "导演监视器", new Vector2(760f, 470f), 0, null, _head);
            _timeline = SpatialBlockCard.Create(_root.transform, TimelineId, "多轨时间轴", new Vector2(820f, 540f), 1, null, _head);
            _drawer = SpatialBlockCard.Create(_root.transform, DrawerId, "剧本 / 资产", new Vector2(660f, 500f), 2, null, _head);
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
                    Open(false, false, false);
                    LastNote = "片场";
                    break;
                case Mode.Overview:
                    // 推远也不能让字变不可读：2.05m 配 0.00112，卡占 23.5°，字比专业态更大。
                    Open(true, false, false);
                    Place(_monitor, 2.05f, -0.62f, 0f, 0.00112f);
                    LastNote = "远场总览";
                    break;
                case Mode.Professional:
                    Open(true, true, true);
                    // 左：剧本/资产与五轨；中：导演监视器；右：选中片段的专业参数（未选中则不出现）。
                    Place(_monitor, 1.62f, -0.55f, 4f, 0.00055f);
                    Place(_timeline, 1.62f, -0.95f, -18f, 0.00050f);
                    Place(_drawer, 1.80f, -0.28f, -16f, 0.00046f);
                    if (_inspector != null) { _inspector.Place(_head, 1.55f, -0.52f, 26f, 0.00058f); if (_inspector.Track.Length > 0) _inspector.Show(true); }
                    LastNote = "专业工作区";
                    break;
                case Mode.Review:
                    Open(true, false, false);
                    Place(_monitor, 1.60f, -0.70f, 0f, 0.00190f);
                    LastNote = "沉浸审片";
                    break;
            }
            bool review = mode == Mode.Review;
            if (_rail != null) _rail.SetVisible(!review);
            if (_reviewBar != null) _reviewBar.Show(review);
            if (review && _reviewBar != null) Sp01MonitorStill.Apply(_monitor.ContentRoot);
            return true;
        }

        /// <summary>退出审片：回到进来之前的布局（施工令 §06「随时恢复此前的剪辑布局」）。</summary>
        public bool ExitReview()
        {
            return SetMode(Sp01Session.PrevLayout == Mode.Review ? Mode.Scene : Sp01Session.PrevLayout);
        }

        public bool SetMode(string name)
        {
            var k = (name ?? "").Trim().ToLowerInvariant();
            if (k == "scene" || k == "片场") return SetMode(Mode.Scene);
            if (k == "overview" || k == "总览") return SetMode(Mode.Overview);
            if (k == "professional" || k == "专业") return SetMode(Mode.Professional);
            if (k == "review" || k == "审片") return SetMode(Mode.Review);
            return false;
        }

        private void Update()
        {
            if (!Ready) return;
            if (_rig == null) _rig = FindAnyObjectByType<Sp01ShotRig>();
            Sp01Session.SyncFromRig(_rig);
            Sp01Session.Tick(Time.deltaTime);
            if (_camLabel != null) _camLabel.text = Sp01Session.Cam;
            if (_stateLabel != null) _stateLabel.text = Sp01Session.StateLine();
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb == null) return;
            if (kb.digit1Key.wasPressedThisFrame) SetMode(Mode.Overview);
            else if (kb.digit2Key.wasPressedThisFrame) SetMode(Mode.Professional);
            else if (kb.digit3Key.wasPressedThisFrame) SetMode(Mode.Review);
            else if (kb.digit0Key.wasPressedThisFrame) SetMode(Mode.Scene);
        }
        private void Open(bool monitor, bool timeline, bool drawer)
        {
            if (_monitor != null) _monitor.SetOpen(monitor);
            if (_timeline != null) _timeline.SetOpen(timeline);
            if (_drawer != null) _drawer.SetOpen(drawer);
        }

        private void Place(SpatialBlockCard card, float distance, float y, float yawDeg, float scale)
        {
            if (card == null || _head == null) return;
            var flat = Vector3.ProjectOnPlane(_head.forward, Vector3.up);
            if (flat.sqrMagnitude < 1e-4f) flat = Vector3.forward;
            flat.Normalize();
            var dir = Quaternion.AngleAxis(yawDeg, Vector3.up) * flat;
            var pos = _head.position + dir * distance + Vector3.up * y;
            var look = Vector3.ProjectOnPlane(dir, Vector3.up); if (look.sqrMagnitude < 1e-4f) look = flat;
            card.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look.normalized, Vector3.up));
            card.transform.localScale = Vector3.one * scale;
            card.Slot.sizeMeters = card.PixelSize * scale;
            card.Slot.preferredDistance = distance;
        }

        private void FillMonitor()
        {
            if (_monitor == null || _monitor.ContentRoot == null) return;
            Panel("Bed", _monitor.ContentRoot, new Color(0.043f, 0.047f, 0.055f, 1f), Vector2.zero, new Vector2(720f, 430f));
            Panel("Scrim", _monitor.ContentRoot, new Color(0.02f, 0.022f, 0.026f, 0.86f), new Vector2(0f, -150f), new Vector2(720f, 118f));
            Label("Shot", _monitor.ContentRoot, Sp01Session.Shot, 22, new Color(0.95f, 0.94f, 0.91f, 1f), -96f);
            _camLabel = Label("Cam", _monitor.ContentRoot, Sp01Session.Cam, 18, new Color(0.72f, 0.75f, 0.79f, 1f), -126f);
            _stateLabel = Label("State", _monitor.ContentRoot, Sp01Session.StateLine(), 18, new Color(0.79f, 0.66f, 0.38f, 1f), -152f);
            Label("Hint", _monitor.ContentRoot, "导演监视器 · 真实机位取景", 15, new Color(0.62f, 0.65f, 0.69f, 1f), 178f);
        }

        private void FillDrawer()
        {
            if (_drawer == null || _drawer.ContentRoot == null) return;
            string[] items = { "《五毛钱的微光》", "SC01 便利店 · 夜", "主演 " + (Sp01EntityRegistry.FindLeadActor()?.name ?? "主演"), "道具 便利店三件套", "舞台 沙盘 / 1:1 双态" };
            for (int i = 0; i < items.Length; i++)
            {
                float y = 96f - i * 58f;
                var row = Panel("Item" + i, _drawer.ContentRoot, new Color(0.12f, 0.13f, 0.15f, 1f), new Vector2(0f, y), new Vector2(600f, 46f));
                Label("Text", row, items[i], 18, new Color(0.80f, 0.82f, 0.85f, 1f));
            }
        }

        private static RectTransform Panel(string name, RectTransform parent, Color color, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false); var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos; rt.sizeDelta = size;
            var img = go.GetComponent<Image>(); img.color = color; img.raycastTarget = false;
            return rt;
        }

        private static TMP_Text Label(string name, RectTransform parent, string text, float size, Color color, float y = 0f)
        {
            var go = new GameObject(name, typeof(RectTransform)); go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform; rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(parent.rect.width, size * 2.2f); rt.anchoredPosition = new Vector2(0f, y);
            var tmp = go.AddComponent<TextMeshProUGUI>(); tmp.text = text; tmp.fontSize = size; tmp.color = color;
            tmp.alignment = TextAlignmentOptions.Center; tmp.raycastTarget = false; return tmp;
        }
    }
}
