using ByteDance.PICO.OpenXR;
using ByteDance.PICO.XR;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// Visual-only director hall behavior. The opaque hall yields to PICO VST;
    /// the emulator's virtual room remains the passthrough environment.
    /// </summary>
    [DefaultExecutionOrder(120)]
    public sealed class WarmHallVisualController : MonoBehaviour
    {
        public Transform hallEnvironment;
        public Transform directorTable;
        public GameObject[] vstHiddenObjects;
        public TabletopDirector tabletop;
        public GameObject[] legacyStageRoots;
        // 房间是固定虚拟场景，沙盘锚点只决定沙盘落点；开启后大厅每帧追锚点会让拱门与首屏 logo 漂移。
        public bool followTabletopAnchor = true;
        public bool usePassthroughState = true;

        private bool? _lastHallVisible;
        private Vector3 _followOffset;
        private bool _followOffsetReady;
        private bool _useHallFog;
        private bool _dupSofaHidden;
        private Light[] _hallLights;
        private bool[] _authoredLightsEnabled;
        private Light _rimLight;
        private Light _tabletopFillLight;
        private Light _tabletopKeyLight;
        private FirstScreenBrandMoment _brandMoment;

        private void Awake()
        {
            if (tabletop == null) tabletop = FindAnyObjectByType<TabletopDirector>();
            _useHallFog = hallEnvironment != null && hallEnvironment.GetComponentInChildren<HallAtmosphere>(true) != null;
            _hallLights = GetComponentsInChildren<Light>(true);
            _authoredLightsEnabled = System.Array.ConvertAll(_hallLights, light => light.enabled);
            if (!Application.isEditor)
            {
                // 2026-11-29（待裁定 §4.1）：去掉 !IsEmulator 硬关。改为「用户开关 + 扩展可用性」动态判定：
                // 模拟器若不提供 VST 扩展，isExtensionEnable 为 false，自动退回暖厅，不会黑屏。
                bool vst = usePassthroughState && PassthroughFeature.isExtensionEnable;
                PassthroughFeature.EnableVideoSeeThrough = vst;
                PXR_Manager.EnableVideoSeeThrough = vst;
            }
            HideLegacyStage();
            EnsureRimLight();
            _brandMoment = GetComponent<FirstScreenBrandMoment>() ?? gameObject.AddComponent<FirstScreenBrandMoment>();
            _brandMoment.Play();
        }

        private void EnsureRimLight()
        {
            if (_rimLight != null) return;
            var go = new GameObject("WarmHall_TabletopRimLight");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0.4f, 2.35f, 1.35f);
            go.transform.LookAt(transform.position + Vector3.up * 0.85f);
            _rimLight = go.AddComponent<Light>();
            _rimLight.type = LightType.Spot;
            _rimLight.color = new Color(1.0f, 0.88f, 0.72f, 1f);
            _rimLight.intensity = 28f;
            _rimLight.range = 6.5f;
            _rimLight.spotAngle = 68f;
            _rimLight.shadows = LightShadows.None;

            var fillGo = new GameObject("WarmHall_TabletopFillLight");
            fillGo.transform.SetParent(transform, false);
            fillGo.transform.localPosition = new Vector3(-0.9f, 1.35f, 0.25f);
            _tabletopFillLight = fillGo.AddComponent<Light>();
            _tabletopFillLight.type = LightType.Point;
            _tabletopFillLight.color = new Color(0.72f, 0.82f, 1.0f, 1f);
            _tabletopFillLight.intensity = 5f;
            _tabletopFillLight.range = 4f;
            _tabletopFillLight.shadows = LightShadows.None;

            var keyGo = new GameObject("WarmHall_TabletopKeyLight");
            keyGo.transform.SetParent(transform, false);
            _tabletopKeyLight = keyGo.AddComponent<Light>();
            _tabletopKeyLight.type = LightType.Directional;
            _tabletopKeyLight.color = new Color(1.0f, 0.93f, 0.82f, 1f);
            _tabletopKeyLight.intensity = 0.85f;
            _tabletopKeyLight.shadows = LightShadows.None;
            keyGo.transform.rotation = Quaternion.Euler(48f, -28f, 0f);
        }

        private void HideLegacyStage()
        {
            if (!_dupSofaHidden && GameObject.Find("sofa_1") != null)
            {
                // 去重方向此前是反的：sofa_1 是运行时拼出的重复沙发，默认位姿悬在
                // Y=1.13 且横在观众位正前方 1.7 m；场景里的 SC01_Blockout/Sofa 位置正确。
                // 保留场景沙发、收起重复件，1:1 首帧才不会糊住茶几与核心道具。
                var dupSofa = GameObject.Find("sofa_1");
                if (dupSofa != null)
                {
                    dupSofa.SetActive(false);
                    _dupSofaHidden = true;
                }
            }
            if (legacyStageRoots == null) return;
            foreach (var go in legacyStageRoots)
            {
                if (go == null || !go.activeSelf) continue;
                // TabletopDirector owns the same room root in scenes built before WarmHall.
                if (tabletop != null && go.transform == tabletop.sceneRoot1to1) continue;
                go.SetActive(false);
            }
        }

        private void LateUpdate()
        {
            HideLegacyStage();
            if (followTabletopAnchor && tabletop != null)
            {
                // 只跟随锚点的位移，不吞掉大厅自身的作者偏移：早先直接把 x/z 写成锚点，
                // 会让拱门与首屏 logo 在进 Play 的瞬间整体跳 0.1 m 并随重定位漂移。
                if (!_followOffsetReady)
                {
                    var a0 = tabletop.TabletopAnchor.position;
                    var p0 = transform.position;
                    _followOffset = new Vector3(p0.x - a0.x, 0f, p0.z - a0.z);
                    _followOffsetReady = true;
                }
                var anchor = tabletop.TabletopAnchor.position;
                var p = transform.position;
                float tx = anchor.x + _followOffset.x;
                float tz = anchor.z + _followOffset.z;
                if (Mathf.Abs(p.x - tx) > 0.0005f || Mathf.Abs(p.z - tz) > 0.0005f)
                    transform.position = new Vector3(tx, p.y, tz);
            }

            bool requested = usePassthroughState && !Application.isEditor &&
                             PassthroughFeature.EnableVideoSeeThrough;
            bool extensionReady = !Application.isEditor && PassthroughFeature.isExtensionEnable;
            // 2026-12-01 D5（待裁定 §4.1 裁决）：模拟器上扩展虽 ready 但系统 VST 色流 disabled，回退暖厅；真机一字不动。
            bool passthrough = requested && extensionReady && !XrEmulatorHeightCompensator.IsEmulator;
            bool tabletopMode = tabletop == null || tabletop.currentMode == TabletopDirector.ScaleMode.TabletopMini;
            bool visible = tabletopMode && !passthrough;
            bool vstTabletop = tabletopMode && passthrough;
            for (int i = 0; i < _hallLights.Length; i++)
                if (_hallLights[i] != null)
                    _hallLights[i].enabled = visible && _authoredLightsEnabled[i];
            // VST 里隐藏大厅灯光，但圆桌和演员仍可见；必须保留专用桌灯，否则只剩黑轮廓。
            if (_rimLight != null) _rimLight.enabled = vstTabletop;
            if (_tabletopFillLight != null) _tabletopFillLight.enabled = vstTabletop;
            if (_tabletopKeyLight != null) _tabletopKeyLight.enabled = vstTabletop;
            if (vstTabletop && _brandMoment != null) _brandMoment.ApplyWarmPassthroughOnce();
            if (hallEnvironment != null && hallEnvironment.gameObject.activeSelf != visible)
                hallEnvironment.gameObject.SetActive(visible);
            if (directorTable != null && tabletop != null)
            {
                bool tableVisible = tabletop.currentMode == TabletopDirector.ScaleMode.TabletopMini;
                if (directorTable.gameObject.activeSelf != tableVisible)
                    directorTable.gameObject.SetActive(tableVisible);
            }
            if (vstHiddenObjects != null)
                foreach (var go in vstHiddenObjects)
                    if (go != null && go.activeSelf != visible) go.SetActive(visible);
            if (visible != _lastHallVisible)
            {
                _lastHallVisible = visible;
                RenderSettings.fog = visible && _useHallFog;
                SyncMainCameraBackground(vstTabletop);
                Debug.Log($"[WarmHall] environment={(visible ? "VR" : tabletopMode ? "VST" : "STUDIO")} requested={requested} extensionReady={extensionReady}");
            }
        }

        internal bool TryGetFixedTableSurface(out Vector3 position)
        {
            position = default;
            if (followTabletopAnchor || directorTable == null) return false;
            var tabletopDeck = directorTable.Find("Table_Inset");
            if (tabletopDeck == null || !tabletopDeck.TryGetComponent<Renderer>(out var renderer)) return false;
            var bounds = renderer.bounds;
            position = new Vector3(bounds.center.x, bounds.max.y, bounds.center.z);
            return true;
        }

        private static void SyncMainCameraBackground(bool vstActive)
        {
            var cam = Camera.main;
            if (cam != null)
            {
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = vstActive
                    ? new Color(0f, 0f, 0f, 0f)
                    : new Color(0.03f, 0.028f, 0.025f, 1f);
            }
            var shotCam = FindAnyObjectByType<Core.ShotLibrary>(FindObjectsInactive.Include)?.ShotCamera;
            CameraShootingConsole.EnsureStudioClearFlags(shotCam);
        }
    }
}
