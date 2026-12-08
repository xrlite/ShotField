using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 视野下方舒适区常驻胶囊栏：
    /// 提供「进入 1:1 片场 ⇄ 回到 1:20 沙盘」与「重置面前」两个高频按钮，支持手柄射线/手势捏合/鼠标点击。
    /// </summary>
    public sealed partial class ScaleToggleCapsule : MonoBehaviour
    {
        private TabletopDirector _tabletop;
        private StudioFadeTransition _fade;
        private Transform _head;
        private TMP_Text _modeLabel;
        private TMP_Text _stabLabel;
        private SteadicamDriver _steadicam;
        private DirectorDockPanel _dock;
        private bool _dockWasOpen;
        private ThreeCardWorkspace _cards;
        private RectTransform _controls;
        private TabletopDirector.ScaleMode _lastMode = (TabletopDirector.ScaleMode)(-1);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (ShotField.Core.SpatialSceneGate.IsSpatialScene()) return;
            EditorCameraFallback.Ensure();
            if (FindAnyObjectByType<ScaleToggleCapsule>(FindObjectsInactive.Include) != null) return;
            if (Camera.main == null) return;
            var go = new GameObject("ScaleToggleCapsule",
                typeof(RectTransform), typeof(Canvas), typeof(TrackedDeviceGraphicRaycaster));
            go.AddComponent<ScaleToggleCapsule>().Build();
        }

        private void Build()
        {
            var canvas = GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = Camera.main;
            canvas.overrideSorting = true;
            canvas.sortingOrder = 3100;
            _head = Camera.main != null ? Camera.main.transform : null;

            var rt = (RectTransform)transform;
            rt.sizeDelta = new Vector2(692f, 76f);
            rt.localScale = Vector3.one * 0.001f;

            _controls = new GameObject("CapsuleControls", typeof(RectTransform)).GetComponent<RectTransform>();
            _controls.SetParent(rt, false);
            _controls.sizeDelta = rt.sizeDelta;
            var capBg = SpatialUiKit.Surface(_controls, "CapsuleBg", Vector2.zero, rt.sizeDelta,
                SpatialUiKit.CornerWindow, SpatialUiKit.Window, border: true, shadow: true,
                useGlass: true, role: SpatialUiKit.TokenRole.Window);
            capBg.GetComponent<Image>().raycastTarget = false;
            _modeLabel = CreateCapsuleButton(_controls, "ToggleScaleBtn", "进入 1:1 片场",
                new Vector2(-248f, 0f), new Vector2(210f, SpatialUiKit.MinTouchHeight), OnToggleScaleClicked);
            _stabLabel = CreateCapsuleButton(_controls, "StabilizeBtn", "稳像:斯坦尼康",
                new Vector2(-43f, 0f), new Vector2(180f, SpatialUiKit.MinTouchHeight), OnStabilizeClicked);
            CreateCapsuleButton(_controls, "RecenterBtn", "重置面前",
                new Vector2(120f, 0f), new Vector2(124f, SpatialUiKit.MinTouchHeight), OnRecenterClicked);
            var dock = _dock = DirectorDockPanel.Create(rt);
            var settings = XrAiConnectionView.Create(rt);
            _leftNav = SpatialLeftNavBar.Create(rt, dock, settings);
            CreateCapsuleButton(_controls, "DockBtn", "工作台",
                new Vector2(254f, 0f), new Vector2(104f, SpatialUiKit.MinTouchHeight),
                () => { settings.Close(); dock.Toggle(); });

            PlaceInComfortZone();
        }

        private static TMP_Text CreateCapsuleButton(RectTransform root, string name, string text,
            Vector2 pos, Vector2 size, UnityEngine.Events.UnityAction onClick,
            SpatialUiKit.Emphasis emphasis = SpatialUiKit.Emphasis.Secondary)
        {
            var btn = SpatialUiKit.Button(root, name, text, pos, size, emphasis, onClick);
            var lbl = btn.GetComponentInChildren<TMP_Text>();
            if (lbl != null) lbl.overflowMode = TextOverflowModes.Overflow;
            return lbl;
        }

        private void OnToggleScaleClicked()
        {
            ResolveRefs();
            Debug.Log($"[UI-CLICK] ScaleToggleCapsule.ToggleScaleBtn currentMode={(_tabletop != null ? _tabletop.currentMode.ToString() : "null")}");
            if (_fade != null) { _fade.ToggleMode(); return; }
            if (_tabletop != null)
            {
                var next = _tabletop.currentMode == TabletopDirector.ScaleMode.TabletopMini
                    ? TabletopDirector.ScaleMode.Immersive1to1
                    : TabletopDirector.ScaleMode.TabletopMini;
                _tabletop.SwitchMode(next);
            }
        }

        private void OnStabilizeClicked()
        {
            ResolveRefs();
            if (_steadicam == null) _steadicam = FindAnyObjectByType<SteadicamDriver>();
            if (_steadicam == null) return;
            string label = _steadicam.CycleMode();
            if (_stabLabel != null) _stabLabel.text = "稳定:" + label;
            Debug.Log("[UI-CLICK] StabilizeBtn -> " + label);
        }

        private void LateUpdate()
        {
            ResolveRefs();
            // 首屏只留一条路：欢迎浮层存在期间胶囊栏闭嘴（它自己 Bootstrap、无延迟，否则第 0 秒就能点到
            // 「回到 1:20 沙盘」，比主入口早两秒多）。用 IsOpen 自检，避免两家 Bootstrap 顺序不确定。
            bool hubOpen = WelcomeHubOverlay.IsOpen;
            bool cardsOpen = _cards != null && (_cards.IsOpen(ThreeCardWorkspace.MonitorId) ||
                _cards.IsOpen(ThreeCardWorkspace.TimelineId) ||
                _cards.IsOpen(ThreeCardWorkspace.DrawerId));
            SetHubSuppressed(hubOpen);
            if (cardsOpen != _suppressed) SetSuppressed(cardsOpen);
            if (_tabletop != null && _tabletop.currentMode != _lastMode)
            {
                _lastMode = _tabletop.currentMode;
                QueueDockPlacementAfterScale();
                if (_modeLabel != null)
                    _modeLabel.text = _lastMode == TabletopDirector.ScaleMode.TabletopMini ? "进入 1:1 片场" : "打开 1:20 沙盘";
            }
            PlaceInComfortZone();
        }
    }
}
