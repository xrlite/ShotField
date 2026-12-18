// SP01 双尺度控制器：沙盘（1:20 语义，窗口里看） ⇄ 1:1 片场（真人尺度，站在柜前）。
// 与老主线 TabletopDirector 语义对齐（同样调 AudioDirector.SetEnvironmentScale、同样记 LastModeNote），
// 实现不同：那套依赖 XROrigin + 沙盘代理根（真机 VR 路径），SP01 目前直接动相机与 Stage 缩放；
// 取景细节见 ScaleRig.Framing.cs（partial）。
// 外部（Spatial 指针 / 胶囊按钮 / 脚本）可调用 SwitchMode / Toggle / ApplyInstant。
using ByteDance.PICO.SpatialAdapter;
using UnityEngine;
namespace ShotField.SP01
{
    [DisallowMultipleComponent]
    public sealed partial class ScaleRig : MonoBehaviour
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
        [Tooltip("设备端把窗口切到 Full Space（1:1 全沉浸，由 PICO OS 6 系统安全边界接管）；退出 1:1 切回 Shared Space。")]
        public bool switchWindowOnDevice = true;
        // 沙盘期专有的视觉补丁：假接地影、展品投影（SpatialPanel 已由 Sp01World 永久隐藏，切回沙盘也不再复活）。
        // 舞台地面与沙盘台面同理：1:1 时舞台放大 20 倍，它们会变成盖住房间下半部的一块大板
        // （2026-12-15 模拟器实测：1:1 视口下半被深色板占满，房间地面与界面全被挡住）。
        static readonly string[] k_SandboxOnlyChildren = { "ExhibitShadow", "ContactShadow", "Floor", "SP01Root/SP01Static/Tabletop" };
        const float k_BlendEnd = 1f;
        bool m_OneToOne;
        float m_Blend = k_BlendEnd;
        bool m_Blending;
        float m_CurrentK;
        float m_BlendStartK;
        bool m_ChromeOneToOne;
        Light[] m_Lights;
        float[] m_LightInt;
        float[] m_LightRange;
        Sp01SpatialChannel m_Channel;
        bool m_Started;
        Coroutine m_WindowRefreshCoroutine;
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
            // 旧场景里该字段序列化为 0；本轮起设备端 1:1 必须真切 Full Space，这里统一开启。
            switchWindowOnDevice = true;
            CaptureLights();
            ApplyInstant(false);
        }
        void Start()
        {
            m_Started = true;
            var vol = Sp01Root.Instance != null ? Sp01Root.Instance.Volume : FindAnyObjectByType<SpatialCamera>();
            if (Application.isPlaying && SpatialAdapterRuntime.Instance != null && vol != null && !vol.WindowOpen)
                SyncSpatialWindow(m_OneToOne);
        }
        void Update()
        {
            if (TogglePressedThisFrame()) Toggle();
            if (m_Blending && m_Blend < k_BlendEnd)
            {
                float targetK = m_OneToOne ? 1f : 0f;
                float remaining = Mathf.Abs(targetK - m_BlendStartK);
                float duration = Mathf.Max(0.01f, blendDuration * Mathf.Max(0.1f, remaining));
                // 夹住单帧 dt，避免场景加载后的卡顿帧把 0.7s 混合一步跳完（切窗中途反向会被跳过）。
                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                m_Blend = Mathf.Min(k_BlendEnd, m_Blend + dt / duration);
                float t = Mathf.SmoothStep(0f, 1f, m_Blend);
                Apply(Mathf.Lerp(m_BlendStartK, targetK, t));
                if (m_Blend >= k_BlendEnd)
                {
                    m_Blending = false;
                    RefreshWindowAnchors(m_OneToOne);
                }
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
            float targetK = immersive ? 1f : 0f;
            if (Sp01ExportBridge.Exporting) return;
            if (m_OneToOne == immersive && (m_Blending || Mathf.Approximately(m_CurrentK, targetK))) return;
            m_OneToOne = immersive;
            m_BlendStartK = m_CurrentK;
            m_Blend = 0f;
            m_Blending = true;
            LastModeNote = immersive ? "切向 1:1 片场" : "切向沙盘";
            ShotField.Core.AudioDirector.SetEnvironmentScale(immersive);
            SyncSpatialWindow(immersive);
        }
        /// <summary>直接落到目标状态，不做插值（供截图 / 外部一次性调用）。</summary>
        public void ApplyInstant(bool immersive)
        {
            m_OneToOne = immersive;
            m_Blend = k_BlendEnd;
            m_Blending = false;
            float targetK = immersive ? 1f : 0f;
            m_BlendStartK = targetK;
            LastModeNote = immersive ? "已落 1:1 片场" : "已落沙盘";
            SyncSpatialWindow(immersive);
            Apply(targetK);
        }
        void SyncSpatialWindow(bool immersive)
        {
            var vol = Sp01Root.Instance != null ? Sp01Root.Instance.Volume : FindAnyObjectByType<SpatialCamera>();
            if (vol == null) return;
            if (Application.isMobilePlatform && !switchWindowOnDevice) return;
            // Android v114: keep the live shared window during the on-site scale transition.
            // Closing it and reopening Full Space left no visible stage or input on OS 6.3.
            bool sharedSite = Application.isMobilePlatform && immersive && !studio;
            bool wantUnconstrained = studio || (immersive && !sharedSite);
            if (sharedSite && vol.WindowOpen && vol.CurrentConfiguration != null &&
                vol.CurrentConfiguration.mode == SpatialCamera.CameraMode.Constrained)
            {
                Debug.Log("[SP01] on-site scale 1:1, retaining shared window");
                RefreshWindowAnchors(true);
                return;
            }
            var expectedMode = wantUnconstrained
                ? SpatialCamera.CameraMode.Unconstrained
                : SpatialCamera.CameraMode.Constrained;
            var cfg = wantUnconstrained
                ? (fullSpaceConfig != null ? fullSpaceConfig : Resources.Load<SpatialCameraConfiguration>("Default Unconstrained Spatial Camera Configuration"))
                : (sharedSpaceConfig != null ? sharedSpaceConfig : Resources.Load<SpatialCameraConfiguration>("Default Spatial Camera Configuration"));
            if (cfg == null || cfg.mode != expectedMode)
            {
                var fallback = Resources.Load<SpatialCameraConfiguration>(wantUnconstrained
                    ? "Default Unconstrained Spatial Camera Configuration"
                    : "Default Spatial Camera Configuration");
                if (fallback != null && fallback.mode == expectedMode) cfg = fallback;
            }
            if (cfg == null || cfg.mode != expectedMode)
            {
                Debug.LogWarning($"[SP01] SyncSpatialWindow aborted: invalid config for mode={expectedMode}");
                return;
            }
            bool configChanged = vol.OutputConfiguration != cfg;
            bool canDriveWindow = Application.isPlaying && SpatialAdapterRuntime.Instance != null;
            if (canDriveWindow && (configChanged || (m_Started && !vol.WindowOpen)))
            {
                // CloseWindow reads CurrentConfiguration.GetInstanceID(), so close BEFORE overwriting OutputConfiguration.
                if (SpatialCamera.Current != null) SpatialCamera.Current.CloseWindow();
                vol.OutputConfiguration = cfg;
                vol.OpenWindow();
            }
            else if (configChanged)
            {
                vol.OutputConfiguration = cfg;
            }
            // 切窗后立即刷新代理头与 1:1 HUD 锚定，并在下一帧再刷一次（容器切换是异步的），确保 UI 在 Full Space 可见可点。
            RefreshWindowAnchors(immersive);
            if (Application.isPlaying && gameObject.activeInHierarchy)
            {
                if (m_WindowRefreshCoroutine != null) StopCoroutine(m_WindowRefreshCoroutine);
                m_WindowRefreshCoroutine = StartCoroutine(RefreshAfterWindowSwitch(immersive));
            }
        }

        void RefreshWindowAnchors(bool immersive)
        {
            var cam = targetCamera != null ? targetCamera : Camera.main;
            Sp01UiAnchor.RefreshAll(cam);
            var exp = V5.V5StudioShellBridge.Instance != null ? V5.V5StudioShellBridge.Instance.Experience : null;
            if (exp != null) exp.RefreshAnchorsNow();
            Physics.SyncTransforms();
            if (Application.isMobilePlatform)
            {
                var ch = FindAnyObjectByType<Sp01SpatialChannel>();
                if (ch != null) ch.RearmInputAfterWindowSwitch();
                Debug.Log("[SP01] window switch immersive=" + immersive + " vol=" + volMode());
            }
        }

        string volMode()
        {
            var vol = Sp01Root.Instance != null ? Sp01Root.Instance.Volume : FindAnyObjectByType<SpatialCamera>();
            return vol != null && vol.CurrentConfiguration != null ? vol.CurrentConfiguration.mode.ToString() : "unknown";
        }

        System.Collections.IEnumerator RefreshAfterWindowSwitch(bool immersive)
        {
            yield return null;
            yield return null;
            m_WindowRefreshCoroutine = null;
            if (this == null) yield break;
            RefreshWindowAnchors(immersive);
            var vol = Sp01Root.Instance != null ? Sp01Root.Instance.Volume : FindAnyObjectByType<SpatialCamera>();
            if (Application.isMobilePlatform && vol != null && vol.CurrentConfiguration != null)
                Debug.Log("[SP01] window switched mode=" + vol.CurrentConfiguration.mode);
        }
        /// <summary>由外部（录制/时间轴）给定时插值进度 0..1，本组件不再自己掺和。</summary>
        public void ApplyBlend(float k)
        {
            m_Blend = Mathf.Clamp01(k);
            m_OneToOne = m_Blend > 0.5f;
            m_Blending = false;
            m_BlendStartK = m_Blend;
            Apply(m_Blend);
        }
        void Apply(float k)
        {
            m_CurrentK = Mathf.Clamp01(k);
            // 1:1 与沙盘两态的界面chorme只认这一次判定：Tab、工具条、Sp01OnSite 三条入口最终都过这里。
            bool one = k > 0.5f; ShowStudio(one);
            if (one != m_ChromeOneToOne)
            {
                m_ChromeOneToOne = one;
                var site = FindAnyObjectByType<Sp01OnSite>();
                if (site != null) site.SyncFromScale(one);
                RefreshWindowAnchors(m_OneToOne);
            }
            if (stage != null)
            {
                var s = Sp01Projects.Atoll ? Mathf.Lerp(1f, 20f, k) : Mathf.Lerp(sandboxStageScale, oneToOneStageScale, k);
                stage.localScale = new Vector3(s, s, s);
                float ratio = Sp01Projects.Atoll ? s : s / Mathf.Max(0.01f, sandboxStageScale);
                if (!Sp01Projects.Atoll) SetLightingRig(k > 0.5f);
                SyncBrokenRenderers(k > 0.5f);
                ScaleLights(ratio); ApplyLightCaps();
                SetSandboxOnlyVisible(k <= 0.5f);
            }
            if (targetCamera != null) ApplyCamera(k);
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
            // 反平方补光在 3.8 倍尺度下会把点光推到 9 倍，实测直接过曝；
            // 这里不做增益（≤1），只随尺度扩范围，亮度保持沙盘口径。
            if (m_Lights == null) return; float f = Mathf.Clamp(ratio * ratio, 0.85f, 1f);
            for (int i = 0; i < m_Lights.Length; i++)
                if (m_Lights[i] != null) { m_Lights[i].intensity = m_LightInt[i] * f; m_Lights[i].range = m_LightRange[i] * ratio; }
        }
        void SetLightingRig(bool full)
        {
            var root = stage != null ? stage : transform;
            // 整棵换：只开 EnvStore/FullScale 而 EnvStore 仍是关的，子物体照样不渲染。场景里只有
            // EnvSet（空房间）没有 EnvStore 时没有替身实景，此时若关掉 Set_FiveMao，1:1 就是空场。
            var env = root.Find("EnvStore");
            var sandboxSet = root.Find("Set_FiveMao");
            bool hasFull = env != null;
            if (env != null && env.gameObject.activeSelf != full) env.gameObject.SetActive(full);
            if (sandboxSet != null && sandboxSet.gameObject.activeSelf == full) sandboxSet.gameObject.SetActive(!full || !hasFull);
            var sandbox = root.Find("Set_FiveMao/Lighting"); var fullScale = root.Find("EnvStore/FullScale");
            if (sandbox != null && sandbox.gameObject.activeSelf == full) sandbox.gameObject.SetActive(!full || !hasFull);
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
