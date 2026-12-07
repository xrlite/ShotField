using ShotField.Core;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    public sealed partial class ActorContextBubble
    {
        private GameObject[] _actorActions;
        private GameObject _replaceProp, _cameraMonitor, _cameraSettings;
        private GameObject _lightIntensityBtn, _lightWarmthBtn, _pathAddPointBtn, _pathPointsToggleBtn;
        private StagePlacedProp _focusedProp;
        private Camera _focusedCamera;
        private Light _focusedLight;
        private Tabletop.VehiclePathNavigator _focusedPath;

        internal static void FocusProp(GameObject prop)
        {
            var bubble = FindAnyObjectByType<ActorContextBubble>();
            var placed = prop != null ? prop.GetComponent<StagePlacedProp>() : null;
            if (bubble == null || placed == null) return;
            bubble.ClearObjectFocus();
            bubble._focusedProp = placed;
            string label = PropLibrary.Find(placed.AssetId)?.displayName ?? "已放置道具";
            bubble._title.text = "道具 · " + label;
        }

        internal static void FocusCamera(Camera camera)
        {
            var bubble = FindAnyObjectByType<ActorContextBubble>();
            if (bubble == null || camera == null || camera == Camera.main) return;
            bubble.ClearObjectFocus();
            bubble._focusedCamera = camera;
            bubble._title.text = "摄影机";
        }

        internal static void FocusLight(Light light)
        {
            var bubble = FindAnyObjectByType<ActorContextBubble>();
            if (bubble == null || light == null) return;
            bubble.ClearObjectFocus();
            bubble._focusedLight = light;
            bubble._title.text = "灯光 · " + light.name;
        }

        internal static bool FocusPath(Tabletop.VehiclePathNavigator path)
        {
            var bubble = FindAnyObjectByType<ActorContextBubble>();
            if (bubble == null || path == null) return false;
            bubble.ClearObjectFocus();
            bubble._focusedPath = path;
            bubble._title.text = "路径 · " + path.name;
            bubble.ShowPathControlPoints(path);
            return true;
        }

        private void ClearObjectFocus()
        {
            _focusedProp = null;
            _focusedCamera = null;
            _focusedLight = null;
            _focusedPath = null;
            _dismissed = false;
            HidePathControlPoints();
        }

        private void BuildObjectActions(Transform root)
        {
            float h = SpatialUiKit.MinTouchHeight;
            _replaceProp = SpatialUiKit.Button(root, "CtxReplacePropBtn", "替换道具", new Vector2(0f, -28f),
                new Vector2(190f, h), SpatialUiKit.Emphasis.Secondary, StartPropReplacement).gameObject;
            _cameraMonitor = SpatialUiKit.Button(root, "CtxCameraMonitorBtn", "查看取景", new Vector2(-102f, -28f),
                new Vector2(176f, h), SpatialUiKit.Emphasis.Secondary, () =>
                {
                    if (_workspace?.OpenPresentation(ThreeCardWorkspace.Presentation.Overview) == true) _dismissed = true;
                }).gameObject;
            _cameraSettings = SpatialUiKit.Button(root, "CtxCameraSettingsBtn", "摄影参数", new Vector2(102f, -28f),
                new Vector2(176f, h), SpatialUiKit.Emphasis.Secondary, () =>
                {
                    _workspace?.InspectCurrentCamera();
                    _dismissed = true;
                }).gameObject;
            _lightIntensityBtn = SpatialUiKit.Button(root, "CtxLightLevelBtn", "调亮度", new Vector2(-102f, -28f),
                new Vector2(176f, h), SpatialUiKit.Emphasis.Secondary, CycleFocusedLightIntensity).gameObject;
            _lightWarmthBtn = SpatialUiKit.Button(root, "CtxLightWarmthBtn", "换色温", new Vector2(102f, -28f),
                new Vector2(176f, h), SpatialUiKit.Emphasis.Secondary, CycleFocusedLightWarmth).gameObject;
            _pathAddPointBtn = SpatialUiKit.Button(root, "CtxPathAddBtn", "加控制点", new Vector2(-102f, -28f),
                new Vector2(176f, h), SpatialUiKit.Emphasis.Secondary, AppendPathControlPoint).gameObject;
            _pathPointsToggleBtn = SpatialUiKit.Button(root, "CtxPathPtsBtn", "显隐控制点", new Vector2(0f, -28f),
                new Vector2(190f, h), SpatialUiKit.Emphasis.Secondary, TogglePathControlPoints).gameObject;
        }

        private void StartPropReplacement()
        {
            if (_focusedProp == null || _workspace == null) return;
            var drawer = _workspace.GetCard(ThreeCardWorkspace.DrawerId);
            if (drawer == null || !drawer.TryGetComponent<AssetDrawerCardView>(out var view)) return;
            _workspace.ShowCard(ThreeCardWorkspace.DrawerId);
            if (view.BeginPropReplacement(_focusedProp))
            {
                _dock?.Close();
                _dismissed = true;
            }
        }

        private void SetVisibleActions()
        {
            bool hasObj = _focusedProp != null || _focusedCamera != null || _focusedLight != null || _focusedPath != null;
            foreach (var action in _actorActions) action.SetActive(!hasObj);
            _replaceProp.SetActive(_focusedProp != null);
            _cameraMonitor.SetActive(_focusedCamera != null);
            _cameraSettings.SetActive(_focusedCamera != null);
            _lightIntensityBtn.SetActive(_focusedLight != null);
            _lightWarmthBtn.SetActive(_focusedLight != null);
            // 路径编辑等接入项目命令与持久化后再放开。
            _pathAddPointBtn.SetActive(false);
            _pathPointsToggleBtn.SetActive(_focusedPath != null);
        }

        private void CycleFocusedLightIntensity()
        {
            if (_focusedLight == null) return;
            _focusedLight.enabled = true;
            _focusedLight.intensity = _focusedLight.intensity < 1.0f ? 1.5f : _focusedLight.intensity < 2.2f ? 2.8f : 0.6f;
        }

        private void CycleFocusedLightWarmth()
        {
            if (_focusedLight == null) return;
            _focusedLight.color = _focusedLight.color.b < 0.78f ? Color.white
                : _focusedLight.color.r < 0.85f ? new Color(1.0f, 0.86f, 0.68f) : new Color(0.75f, 0.88f, 1.0f);
        }
    }
}
