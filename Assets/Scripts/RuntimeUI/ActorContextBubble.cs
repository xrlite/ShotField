using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 对象上下文工具条（C 类）：仅在选中演员时出现于角色上方偏侧，不遮挡角色本身；
    /// 沙盘模式下兼作微缩角色的高位识别标，录制中自动隐藏。
    /// </summary>
    public sealed partial class ActorContextBubble : MonoBehaviour
    {
        private GameObject _root;
        private TMP_Text _title;
        private ActorNavigator _bound;
        private bool _dismissed;
        private ThreeCardWorkspace _workspace;
        private TabletopDirector _tabletop;
        private ActorPossessionController _possession;
        private DirectorDockPanel _dock;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (ShotField.Core.SpatialSceneGate.IsSpatialScene()) return;
            if (FindAnyObjectByType<ActorContextBubble>(FindObjectsInactive.Include) != null) return;
            var go = new GameObject("[ActorContextBubble]");
            go.AddComponent<ActorContextBubble>();
        }

        private void Awake()
        {
            Build();
            ActorSelection.Changed += OnSelectionChanged;
            OnSelectionChanged(ActorSelection.Current);
        }

        private void OnDestroy()
        {
            ActorSelection.Changed -= OnSelectionChanged;
            HidePathControlPoints();
        }

        private void OnSelectionChanged(ActorNavigator actor)
        {
            _bound = actor;
            // 切换尺度会重新登记演员，路径仍指向同一权威实例。
            if (_focusedPath != null && _tabletop != null && _pathFocusScale != _tabletop.currentMode) return;
            _focusedProp = null;
            _focusedCamera = null;
            _focusedLight = null;
            _focusedPath = null;
            HidePathControlPoints();
            _dismissed = false;
            if (_title != null && actor != null) _title.text = "演员 · " + actor.name;
        }

        private void Build()
        {
            _root = new GameObject("ActorContextCanvas", typeof(RectTransform), typeof(Canvas),
                typeof(TrackedDeviceGraphicRaycaster));
            _root.transform.SetParent(transform, false);
            var canvas = _root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = Camera.main;
            canvas.sortingOrder = 3250;
            var rt = (RectTransform)_root.transform;
            rt.sizeDelta = new Vector2(490f, 132f);
            rt.localScale = Vector3.one * 0.001f;

            var bg = SpatialUiKit.Surface(rt, "Bg", Vector2.zero, rt.sizeDelta,
                SpatialUiKit.CornerWindow, SpatialUiKit.Window, border: true, shadow: true,
                useGlass: true, role: SpatialUiKit.TokenRole.Window);
            bg.GetComponent<Image>().raycastTarget = false;

            _title = RuntimeUiFactory.CreateTmpLabel(rt, "ActorTitle", "演员", (int)SpatialUiKit.Subtitle,
                new Vector2(-88f, 34f), new Vector2(264f, 32f), SpatialUiKit.Gold, FontStyle.Bold);
            _title.alignment = TextAlignmentOptions.MidlineLeft;

            var closeBtn = SpatialUiKit.Button(rt, "CtxCloseBtn", "×",
                new Vector2(204f, 34f), new Vector2(56f, SpatialUiKit.MinTouchHeight),
                SpatialUiKit.Emphasis.Ghost, () => _dismissed = true);
            var closeLbl = closeBtn.GetComponentInChildren<TMP_Text>();
            if (closeLbl != null) closeLbl.fontSize = SpatialUiKit.Body;
            _actorActions = new[]
            {
                SpatialUiKit.Button(rt, "CtxCloseupBtn", "特写机位",
                    new Vector2(-156f, -28f), new Vector2(138f, SpatialUiKit.MinTouchHeight),
                    SpatialUiKit.Emphasis.Secondary, TriggerCloseup).gameObject,
                SpatialUiKit.Button(rt, "CtxPerformBtn", "附身表演",
                    new Vector2(0f, -28f), new Vector2(138f, SpatialUiKit.MinTouchHeight),
                    SpatialUiKit.Emphasis.Secondary, TriggerPerform).gameObject,
                SpatialUiKit.Button(rt, "CtxPoseBtn", "精修姿势",
                    new Vector2(156f, -28f), new Vector2(138f, SpatialUiKit.MinTouchHeight),
                    SpatialUiKit.Emphasis.Secondary, TriggerPose).gameObject
            };
            BuildObjectActions(rt);
            _root.SetActive(false);
        }

        private void LateUpdate()
        {
            if (_root == null) return;
            if (_workspace == null) _workspace = FindAnyObjectByType<ThreeCardWorkspace>();
            if (_tabletop == null) _tabletop = FindAnyObjectByType<TabletopDirector>();
            if (_possession == null) _possession = FindAnyObjectByType<ActorPossessionController>();
            if (_dock == null) _dock = FindAnyObjectByType<DirectorDockPanel>(FindObjectsInactive.Include);

            bool recording = (_workspace != null && _workspace.IsRecordingFocus) ||
                             (_possession != null && _possession.IsRecording);
            // 2026-12-06：导演机面板开着时收起气泡。它的四个按钮在实拍页都有同名入口，
            // 而 1:1 下它会缩在远处露出一块深蓝小条，与新窗口并排像另一个时代的产物。
            bool dockOpen = _dock != null && _dock.IsOpen;
            bool mini = _tabletop != null && _tabletop.currentMode == TabletopDirector.ScaleMode.TabletopMini;
            bool objectSelected = _focusedProp != null || _focusedCamera != null ||
                                  _focusedLight != null || _focusedPath != null;
            Vector3 anchor = Vector3.zero;
            bool valid = objectSelected ? TryFocusedObjectAnchor(mini, out anchor) :
                _bound != null && (_bound.gameObject.activeInHierarchy ||
                    (mini && _bound.TryGetComponent<ShotField.Core.SemanticMarker>(out var marker) &&
                     _tabletop.IsAuthorityFor(marker)));
            bool show = valid && !_dismissed && !WelcomeHubOverlay.IsOpen && !recording && !dockOpen &&
                        (_workspace == null || _workspace.CurrentPresentation == ThreeCardWorkspace.Presentation.Scene);
            if (_root.activeSelf != show) _root.SetActive(show);
            RefreshFocusedPathMarkers(show, mini);
            if (!show || Camera.main == null) return;
            SetVisibleActions();
            if (!objectSelected)
                anchor = (mini ? _tabletop.WorldToTabletop(_bound.transform.position) : _bound.transform.position)
                    + Vector3.up * (mini ? 0.24f : 2.10f);
            _root.transform.localScale = Vector3.one * (mini ? 0.00050f : 0.00095f);
            _root.transform.position = anchor;
            Vector3 away = anchor - Camera.main.transform.position;
            away.y = 0f;
            if (away.sqrMagnitude > 0.001f)
                _root.transform.rotation = Quaternion.LookRotation(away.normalized, Vector3.up);
        }

        private void TriggerCloseup()
        {
            var shooter = FindAnyObjectByType<CameraShootingConsole>();
            shooter?.ApplyShotPreset(2);
            _workspace?.ShowCard(ThreeCardWorkspace.MonitorId);
        }

        private void TriggerPerform()
        {
            var perf = FindAnyObjectByType<ActorPerformancePanel>();
            perf?.TogglePossessRecord();
        }

        private void TriggerPose()
        {
            var dock = FindAnyObjectByType<DirectorDockPanel>(FindObjectsInactive.Include);
            if (dock == null) return;
            dock.OpenTab(2);
            foreach (var b in dock.GetComponentsInChildren<Button>(true))
                if (b.name == "RefinePoseBtn") { b.onClick.Invoke(); break; }
        }
    }
}
