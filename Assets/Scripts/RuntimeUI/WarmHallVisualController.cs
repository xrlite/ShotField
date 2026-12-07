using ByteDance.PICO.OpenXR;
#if !ENABLE_PICO_OPENXR_SDK
using ByteDance.PICO.XR;
#endif
using ShotField.Studio;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// Visual-only director hall behavior. The opaque hall yields to PICO VST;
    /// the emulator's virtual room remains the passthrough environment.
    /// </summary>
    [DefaultExecutionOrder(120)]
    public sealed partial class WarmHallVisualController : MonoBehaviour
    {
        public Transform hallEnvironment;
        public Transform directorTable;
        public GameObject[] vstHiddenObjects;
        public TabletopDirector tabletop;
        public GameObject[] legacyStageRoots;
        // 房间是固定虚拟场景，沙盘锚点只决定沙盘落点；开启后大厅每帧追锚点会让拱门与首屏 logo 漂移。
        public bool followTabletopAnchor = true;
        public bool usePassthroughState = true;

        public bool IsVstPassthroughActive { get; private set; }
        public static bool IsAnyVstPassthroughActive { get; private set; }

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
                // 动态判定 VST：若模拟器无 VST 扩展，isExtensionEnable 为 false，自动退回暖厅。
                bool vst = usePassthroughState && PassthroughFeature.isExtensionEnable;
                PassthroughFeature.EnableVideoSeeThrough = vst;
#if !ENABLE_PICO_OPENXR_SDK
                PXR_Manager.EnableVideoSeeThrough = vst;
#endif
            }
            HideLegacyStage();
            EnsureRimLight();
            _brandMoment = GetComponent<FirstScreenBrandMoment>() ?? gameObject.AddComponent<FirstScreenBrandMoment>();
            _brandMoment.Play();
        }

        private void HideLegacyStage()
        {
            if (!_dupSofaHidden)
            {
                // 收起运行时重复拼出的 sofa_1，保留场景里的 SC01_Blockout/Sofa。
                var dupSofa = GameObject.Find("sofa_1");
                if (dupSofa != null) { dupSofa.SetActive(false); _dupSofaHidden = true; }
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

            bool requested = usePassthroughState && !Application.isEditor && PassthroughFeature.EnableVideoSeeThrough;
            bool extensionReady = !Application.isEditor && PassthroughFeature.isExtensionEnable;
            // 模拟器上扩展虽 ready 但系统 VST 色流 disabled，回退虚拟工作室；真机一字不动。
            bool passthrough = requested && extensionReady && !XrEmulatorHeightCompensator.IsEmulator;
            IsVstPassthroughActive = passthrough;
            IsAnyVstPassthroughActive = passthrough;

            bool tabletopMode = tabletop == null || tabletop.currentMode == TabletopDirector.ScaleMode.TabletopMini;
            bool visible = tabletopMode && !passthrough;
            bool vstTabletop = tabletopMode && passthrough;
            bool studioTakesOver = StudioEnvironment.Instance != null && StudioEnvironment.Instance.IsManagingHall;

            for (int i = 0; i < _hallLights.Length; i++)
                if (_hallLights[i] != null)
                    _hallLights[i].enabled = (!studioTakesOver || vstTabletop) && visible && _authoredLightsEnabled[i];
            // VST 里隐藏工作室与大厅灯光，但沙盘和演员仍可见；保留专用桌灯避免黑轮廓。
            if (_rimLight != null) _rimLight.enabled = vstTabletop;
            if (_tabletopFillLight != null) _tabletopFillLight.enabled = vstTabletop;
            if (_tabletopKeyLight != null) _tabletopKeyLight.enabled = vstTabletop;
            if (vstTabletop && _brandMoment != null) _brandMoment.ApplyWarmPassthroughOnce();

            if (!studioTakesOver && hallEnvironment != null && hallEnvironment.gameObject.activeSelf != visible)
                hallEnvironment.gameObject.SetActive(visible);
            if (directorTable != null && tabletop != null)
            {
                bool tableVisible = tabletop.currentMode == TabletopDirector.ScaleMode.TabletopMini;
                if (directorTable.gameObject.activeSelf != tableVisible)
                    directorTable.gameObject.SetActive(tableVisible);
            }
            if (!studioTakesOver && vstHiddenObjects != null)
                foreach (var go in vstHiddenObjects)
                    if (go != null && go.activeSelf != visible) go.SetActive(visible);

            if (visible != _lastHallVisible)
            {
                _lastHallVisible = visible;
                if (!studioTakesOver || vstTabletop)
                {
                    RenderSettings.fog = visible && _useHallFog;
                    SyncMainCameraBackground(vstTabletop);
                }
                Debug.Log($"[WarmHall] environment={(visible ? "VR" : tabletopMode ? "VST" : "STUDIO")} requested={requested} extensionReady={extensionReady}");
            }
        }
    }
}
