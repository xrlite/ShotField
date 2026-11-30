using TMPro;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>胶囊栏只放尺度切换、拍一镜和召回沙盘。</summary>
    public sealed partial class ScaleToggleCapsule : MonoBehaviour
    {
        private const float Distance = 1.05f;
        private const float Pitch = 24f;
        private const float ImmersiveDropPixels = 60f;
        private static readonly Vector2 PanelSize = new Vector2(536f, 68f);

        private TabletopDirector _tabletop;
        private StudioFadeTransition _fade;
        private Transform _head;
        private TMP_Text _modeLabel;
        private TMP_Text _stabLabel;
        private SteadicamDriver _steadicam;
        private DirectorNavigationRail _navigation;
        private XrAiConnectionView _drawer;
        private TabletopDirector.ScaleMode _lastMode = (TabletopDirector.ScaleMode)(-1);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            EditorCameraFallback.Ensure();
            if (FindAnyObjectByType<ScaleToggleCapsule>(FindObjectsInactive.Include) != null) return;
            var camera = Camera.main;
            if (camera == null) return;

            var zones = new GameObject("ShotFieldUiZones").transform;
            var canvas = ShotFieldUI.CreateWorldCanvas(zones, camera, PanelSize);
            canvas.name = "ScaleToggleCapsule";
            canvas.gameObject.AddComponent<ScaleToggleCapsule>().Build(canvas, camera);
        }

        private void Build(RectTransform canvas, Camera camera)
        {
            _head = camera.transform;
            var backdrop = ShotFieldUI.CreatePanel(canvas, PanelSize, ShotFieldUI.PanelCornerPixels);
            backdrop.name = "CapsuleBg";
            _drawer = XrAiConnectionView.Create(canvas, this);
            _navigation = DirectorNavigationRail.Create(canvas.parent, camera, _drawer);
            var dock = _drawer.Dock;
            var recenter = ShotFieldUI.CreateButton(backdrop, ShotFieldUI.ButtonKind.Secondary,
                "移到眼前", new Vector2(-175f, 0f), 142f, OnRecenterClicked);
            recenter.name = "RecenterBtn";
            var capture = ShotFieldUI.CreateButton(backdrop, ShotFieldUI.ButtonKind.Secondary,
                "拍一镜", new Vector2(-13f, 0f), 142f, dock.CaptureTake);
            capture.name = "CaptureTakeBtn";
            var toggle = ShotFieldUI.CreateButton(backdrop, ShotFieldUI.ButtonKind.Primary,
                "进入 1:1 片场", new Vector2(160f, 0f), 164f, OnToggleScaleClicked);
            toggle.name = "ToggleScaleBtn";
            _modeLabel = toggle.GetComponentInChildren<TMP_Text>();
            SpatialUiMotion.AttachButtonMotion(backdrop.gameObject);
            PlaceInComfortZone();
        }

        internal void BindStabilizeLabel(TMP_Text label) => _stabLabel = label;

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

        internal void OnStabilizeClicked()
        {
            ResolveRefs();
            if (_steadicam == null) _steadicam = FindAnyObjectByType<SteadicamDriver>();
            if (_steadicam == null) return;
            string label = _steadicam.CycleMode();
            if (_stabLabel != null) _stabLabel.text = "稳像: " + label;
            Debug.Log("[UI-CLICK] StabilizeBtn -> " + label);
        }

        private void OnRecenterClicked()
        {
            ResolveRefs();
            Debug.Log("[UI-CLICK] ScaleToggleCapsule.RecenterBtn clicked");
            if (_tabletop == null || _head == null) return;
            Vector3 fwd = new Vector3(_head.forward.x, 0f, _head.forward.z);
            if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
            _tabletop.TabletopAnchor.position = _head.position + fwd.normalized * 0.90f;
            _tabletop.TabletopAnchor.position = new Vector3(_tabletop.TabletopAnchor.position.x,
                Mathf.Max(0.65f, _head.position.y - 0.65f), _tabletop.TabletopAnchor.position.z);
        }

        private void LateUpdate()
        {
            ResolveRefs();
            bool hubOpen = WelcomeHubOverlay.IsOpen;
            if (hubOpen != _suppressed) SetSuppressed(hubOpen);
            _navigation.Refresh(_head, _tabletop, !hubOpen);
            _drawer.RefreshPose(_head, _tabletop);
            if (_tabletop != null && _tabletop.currentMode != _lastMode)
            {
                _lastMode = _tabletop.currentMode;
                if (_modeLabel != null)
                    _modeLabel.text = _lastMode == TabletopDirector.ScaleMode.TabletopMini ? "进入 1:1 片场" : "回到沙盘";
            }
            PlaceInComfortZone();
        }

        private void PlaceInComfortZone()
        {
            if (_head == null) return;
            float pitch = Pitch * Mathf.Deg2Rad;
            bool immersive = _tabletop != null && _tabletop.currentMode == TabletopDirector.ScaleMode.Immersive1to1;
            float drop = Mathf.Sin(pitch) * Distance;
            if (immersive) drop += ShotFieldUI.ToMeters(ImmersiveDropPixels);
            float horizontal = Mathf.Sqrt(Distance * Distance - drop * drop);
            var target = _head.position + SpatialUiZonePose.HorizontalForward(_head) * horizontal
                - Vector3.up * drop;
            SpatialUiZonePose.Place((RectTransform)transform, _head, target, _tabletop);
        }

        private void ResolveRefs()
        {
            if ((_head == null || _head.position.y < 0.30f) && Camera.main != null)
                _head = Camera.main.transform;
            if (_tabletop == null) _tabletop = FindAnyObjectByType<TabletopDirector>();
            if (_fade == null) _fade = FindAnyObjectByType<StudioFadeTransition>();
        }
    }
}
