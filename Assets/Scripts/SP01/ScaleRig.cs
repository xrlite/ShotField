// SP01 双尺度控制器：沙盘（1:20 语义，窗口里看） ⇄ 1:1 片场（真人尺度，站在柜前）。
//
// 与老主线 TabletopDirector 的关系：
//   - 语义对齐：同样是「沙盘微缩 ⇄ 沉浸 1:1」两态，同样在切换时调 AudioDirector.SetEnvironmentScale，
//     同样记录 LastModeNote 供排查。
//   - 实现不同：TabletopDirector 依赖 XROrigin + 沙盘代理根 + EditableCaseStage，属于真机 VR 路径；
//     SP01 目前是无 XR 的编辑器/模拟器预览相机，所以这里直接动相机与 Stage 缩放，
//     等 XR rig 接进 SP01 后再把入口换成 TabletopDirector，本类只保留"预览相机"分支。
//
// 外部（Spatial 指针 / 胶囊按钮 / 脚本）可调用 SwitchMode / Toggle / ApplyInstant。
using ByteDance.PICO.SpatialAdapter;
using UnityEngine;
namespace ShotField.SP01
{
    [DisallowMultipleComponent]
    public sealed class ScaleRig : MonoBehaviour
    {
        [Header("引用")]
        public Transform stage;
        public Camera targetCamera;
        [Header("沙盘态（1:20 语义）")]
        public Vector3 sandboxCameraPosition = new Vector3(0.32f, 0.46f, -0.95f);
        public Vector3 sandboxCameraEuler = new Vector3(25f, 327.8f, 0f);
        public float sandboxStageScale = 1.25f;
        [Header("1:1 态（真人尺度，柜面到腰）")]
        public Vector3 oneToOneCameraPosition = new Vector3(0.15f, 1.55f, -2.45f);
        public Vector3 oneToOneLookAt = new Vector3(0.02f, 0.72f, 0.14f);
        public float oneToOneStageScale = 3.8f;
        [Header("切换")]
        public float blendDuration = 0.7f;
        public KeyCode toggleKey = KeyCode.Tab;
        public bool hideSandboxVisualsInOneToOne = true;
        [Header("SpatialAdapter 空间模式")]
        public SpatialCameraConfiguration sharedSpaceConfig;
        public SpatialCameraConfiguration fullSpaceConfig;
        // 沙盘期专有的视觉补丁：假接地影、展品投影（SpatialPanel 已由 Sp01World 永久隐藏，切回沙盘也不再复活）。
        static readonly string[] k_SandboxOnlyChildren = { "ExhibitShadow", "ContactShadow" };
        const float k_BlendEnd = 1f;
        bool m_OneToOne;
        float m_Blend = k_BlendEnd;
        bool m_ChromeOneToOne;
        Light[] m_Lights;
        float[] m_LightInt;
        float[] m_LightRange;
        Sp01SpatialChannel m_Channel;
        void OnEnable()
        {
            m_Channel = FindAnyObjectByType<Sp01SpatialChannel>();
            if (m_Channel != null) m_Channel.ToggleScaleRequested += OnSpatialToggle;
        }
        void OnDisable()
        {
            if (m_Channel != null) m_Channel.ToggleScaleRequested -= OnSpatialToggle;
        }
        void OnSpatialToggle(bool _) => Toggle();
        public bool IsOneToOne => m_OneToOne;
        public bool IsImmersive => m_OneToOne;
        public float Blend => m_Blend;
        public string LastModeNote { get; private set; } = "未切换";
        void Awake()
        {
            if (targetCamera == null) targetCamera = Camera.main;
            CaptureLights();
            ApplyInstant(false);
        }
        void Update()
        {
            if (TogglePressedThisFrame()) Toggle();
            if (m_Blend < k_BlendEnd)
            {
                m_Blend = Mathf.Min(k_BlendEnd, m_Blend + Time.unscaledDeltaTime / Mathf.Max(0.01f, blendDuration));
                Apply(Mathf.SmoothStep(0f, 1f, m_Blend));
            }
        }
        // 工程已切到 Input System 包：直接读 UnityEngine.Input 会每帧抛 InvalidOperationException，
        // 且异常发生在混合之前，导致切换永远停在起点（这就是"按 Tab 没反应"的真因）。
        bool TogglePressedThisFrame()
        {
            if (toggleKey == KeyCode.None) return false;
#if ENABLE_INPUT_SYSTEM
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb == null) return false;
            switch (toggleKey)
            {
                case KeyCode.Tab: return kb.tabKey.wasPressedThisFrame;
                case KeyCode.Space: return kb.spaceKey.wasPressedThisFrame;
                case KeyCode.Return: return kb.enterKey.wasPressedThisFrame;
                case KeyCode.T: return kb.tKey.wasPressedThisFrame;
                default: return false;
            }
#elif ENABLE_LEGACY_INPUT_MANAGER
            var kb = UnityEngine.InputSystem.Keyboard.current;
            return kb != null && kb.tabKey.wasPressedThisFrame;
#else
            return false;
#endif
        }
        public void Toggle() => SwitchMode(!m_OneToOne);
        public void EnterOneToOne() => SwitchMode(true);
        public void ExitOneToOne() => SwitchMode(false);
        /// <summary>切换目标态：走插值。语义与 TabletopDirector.SwitchMode 对齐。</summary>
        public void SwitchMode(bool immersive)
        {
            if (m_OneToOne == immersive && m_Blend >= k_BlendEnd) return;
            m_OneToOne = immersive;
            m_Blend = 0f;
            LastModeNote = immersive ? "切向 1:1 片场" : "切向沙盘";
            ShotField.Core.AudioDirector.SetEnvironmentScale(immersive);
            SyncSpatialWindow(immersive);
        }
        /// <summary>直接落到目标状态，不做插值（供截图 / 外部一次性调用）。</summary>
        public void ApplyInstant(bool immersive)
        {
            m_OneToOne = immersive;
            m_Blend = k_BlendEnd;
            LastModeNote = immersive ? "已落 1:1 片场" : "已落沙盘";
            Apply(immersive ? 1f : 0f);
            SyncSpatialWindow(immersive);
        }
        void SyncSpatialWindow(bool immersive)
        {
            var vol = Sp01Root.Instance != null ? Sp01Root.Instance.Volume : FindAnyObjectByType<SpatialCamera>();
            if (vol == null) return;
            var cfg = immersive
                ? (fullSpaceConfig != null ? fullSpaceConfig : Resources.Load<SpatialCameraConfiguration>("Default Unconstrained Spatial Camera Configuration"))
                : (sharedSpaceConfig != null ? sharedSpaceConfig : Resources.Load<SpatialCameraConfiguration>("Default Spatial Camera Configuration"));
            if (cfg == null || vol.OutputConfiguration == cfg) return;
            vol.OutputConfiguration = cfg;
            if (Application.isPlaying && SpatialAdapterRuntime.Instance != null) vol.OpenWindow();
        }
        /// <summary>由外部（录制/时间轴）给定时插值进度 0..1，本组件不再自己掺和。</summary>
        public void ApplyBlend(float k)
        {
            m_Blend = Mathf.Clamp01(k);
            m_OneToOne = m_Blend > 0.5f;
            Apply(m_Blend);
        }
        void Apply(float k)
        {
            // 1:1 与沙盘两态的界面chorme只认这一次判定：Tab、工具条、Sp01OnSite 三条入口最终都过这里。
            bool one = k > 0.5f;
            if (one != m_ChromeOneToOne)
            {
                m_ChromeOneToOne = one;
                var site = FindAnyObjectByType<Sp01OnSite>();
                if (site != null) site.SyncFromScale(one);
            }
            if (stage != null)
            {
                var s = Mathf.Lerp(sandboxStageScale, oneToOneStageScale, k);
                stage.localScale = new Vector3(s, s, s);
                float ratio = s / Mathf.Max(0.01f, sandboxStageScale);
                SetLightingRig(k > 0.5f);
                ScaleLights(ratio);
                SetSandboxOnlyVisible(k <= 0.5f);
            }
            if (targetCamera != null)
            {
                var pos = Vector3.Lerp(sandboxCameraPosition, oneToOneCameraPosition, k);
                var sandboxRot = Quaternion.Euler(sandboxCameraEuler);
                var toLook = oneToOneLookAt - oneToOneCameraPosition;
                var oneRot = toLook.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(toLook, Vector3.up) : sandboxRot;
                targetCamera.transform.SetPositionAndRotation(pos, Quaternion.Slerp(sandboxRot, oneRot, k));
            }
        }
        void CaptureLights()
        {
            var root = stage != null ? stage : transform;
            m_Lights = root.GetComponentsInChildren<Light>(true);
            m_LightInt = new float[m_Lights.Length]; m_LightRange = new float[m_Lights.Length]; var rs = m_Lights;
            for (int i = 0; i < m_Lights.Length; i++) { m_LightInt[i] = rs[i].intensity; m_LightRange[i] = rs[i].range; }
        }
        void ScaleLights(float ratio)
        {
            if (m_Lights == null) return; float f = ratio * ratio;
            for (int i = 0; i < m_Lights.Length; i++)
                if (m_Lights[i] != null) { m_Lights[i].intensity = m_LightInt[i] * f; m_Lights[i].range = m_LightRange[i] * ratio; }
        }
        void SetLightingRig(bool full)
        {
            var root = stage != null ? stage : transform;
            var sandbox = root.Find("Set_FiveMao/Lighting");
            var fullScale = root.Find("EnvStore/FullScale");
            if (sandbox != null && sandbox.gameObject.activeSelf == full) sandbox.gameObject.SetActive(!full);
            if (fullScale != null && fullScale.gameObject.activeSelf != full) fullScale.gameObject.SetActive(full);
        }        // 每次按名字现查，不缓存：这些件会被外部（含我们自己排障时）单独 SetActive，
        // 缓存指针一过期就再也收不起来——这是上一版"1:1 收面板不生效"的根因。
        void SetSandboxOnlyVisible(bool visible)
        {
            var root = stage != null ? stage : transform;
            for (int i = 0; i < k_SandboxOnlyChildren.Length; i++)
            {
                var child = root.Find(k_SandboxOnlyChildren[i]);
                if (child == null) continue;
                bool want = !hideSandboxVisualsInOneToOne || visible;
                if (child.gameObject.activeSelf != want) child.gameObject.SetActive(want);
            }
        }
    }
}
