using System.Collections.Generic;
using UnityEngine;

namespace ShotField.Studio
{
    /// <summary>
    /// 工作室环境总管（2026-12-06 空间艺术指导专项）。
    /// 只负责三层空间中的 A「Studio Environment」：
    /// - 切换工作室主题并彻底释放旧主题 Mesh/Material/Texture2D；
    /// - 1:1 模式、离线正式抓帧（CaptureVisibilityGuard）及真机 VST 透视时整层退避，不污染成片与透视；
    /// - 不读写演员、道具、走位、摄影机、镜头快照或时间轴。
    /// </summary>
    [DefaultExecutionOrder(200)]
    public sealed partial class StudioEnvironment : MonoBehaviour
    {
        private const string PrefKey = "ShotField.StudioTheme.v1";
        private const string HallPath = "[WarmHall]/HallEnvironment";

        public static StudioEnvironment Instance { get; private set; }
        public static System.Action<StudioThemeDefinition> Changed;

        [Header("Hero Prop LOD Prefabs (可选：场景序列化绑定以进 APK)")]
        [SerializeField] private GameObject daylightTablePrefab;
        [SerializeField] private GameObject forgeTablePrefab;
        [SerializeField] private GameObject commandTablePrefab;
        [SerializeField] private GameObject loungeChairPrefab;
        [SerializeField] private GameObject sculptureVasePrefab;

        private readonly List<Object> _allocatedAssets = new List<Object>();
        private GameObject _themeRoot;
        private GameObject _hall;
        private Light[] _legacyLights;
        private Renderer[] _legacyRenderers;
        private GameObject[] _legacyStageShells;
        private StudioThemeDefinition _current;
        private bool _captured;
        private Color _origFog;
        private float _origFogDensity;
        private bool _origFogEnabled;
        private Material _origSky;
        private CameraClearFlags _origClear;
        private Color _origBackground;
        private bool _wasImmersive;
        private bool _wasCapturing;
        private bool _wasVst;

        public StudioThemeDefinition Current => _current;
        public bool IsManagingHall => _hall != null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            // 正式入口只有已保存的 SP01_Studio（起步为透视沙盘）；旧展厅只服务于显式保存的遗留场景，
            // 不能在新建/未保存的 Untitled 空场景里自动长出“白昼展厅”，否则会与正式沙盘链路混淆。
            if (string.IsNullOrEmpty(scene.path)) return;
            if (scene.name.StartsWith("SP01")) return;
            if (Instance != null) return;
            var existing = FindAnyObjectByType<StudioEnvironment>(FindObjectsInactive.Include);
            if (existing != null) { Instance = existing; return; }
            var go = new GameObject("[StudioEnvironment]");
            Instance = go.AddComponent<StudioEnvironment>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
        }

        private void OnEnable() => HookCaptureScope(true);
        private void OnDisable() => HookCaptureScope(false);

        private void Start()
        {
            CollectLegacyHall();
            Apply(PlayerPrefs.GetString(PrefKey, "daylight"));
        }

        public void Apply(string id)
        {
            Capture();
            _current = StudioThemeDefinition.Get(id);
            PlayerPrefs.SetString(PrefKey, _current.Id);
            PlayerPrefs.Save();

            DestroyThemeRoot();
            _themeRoot = new GameObject("[StudioTheme_" + _current.Id + "]");
            _themeRoot.transform.SetParent(transform, false);

            var assets = new StudioThemeAssets
            {
                DaylightTable = daylightTablePrefab,
                ForgeTable = forgeTablePrefab,
                CommandTable = commandTablePrefab,
                LoungeChair = loungeChairPrefab,
                SculptureVase = sculptureVasePrefab
            };
            StudioRoomFactory.Build(_current, _themeRoot.transform, assets, _allocatedAssets);
            AssignStudioLayer(_themeRoot);
            SyncVisibilityState(force: true);
            Changed?.Invoke(_current);
        }

        private void Capture()
        {
            if (_captured) return;
            _captured = true;
            _origFog = RenderSettings.fogColor;
            _origFogDensity = RenderSettings.fogDensity;
            _origFogEnabled = RenderSettings.fog;
            _origSky = RenderSettings.skybox;
            var cam = Camera.main;
            if (cam != null)
            {
                _origClear = cam.clearFlags;
                _origBackground = cam.backgroundColor;
            }
        }

        // 格1 B方案：v02 高分辨率烘焙（ambient 1.0 / res 20 / max 2048）。v01 资产完整保留可回退。
        public const string DaylightResource = "ShotFieldDaylightV02/";

        [System.Serializable]
        public sealed class DaylightLightmaps
        {
            public int count;
            public int[] indices;
            public Vector4[] scaleOffsets;
        }

        public static bool TryInstantiateDaylight(Transform parent)
        {
            var prefab = Resources.Load<GameObject>(DaylightResource + "Room");
            var manifest = Resources.Load<TextAsset>(DaylightResource + "Lightmaps");
            if (prefab == null || manifest == null) return false;
            var data = JsonUtility.FromJson<DaylightLightmaps>(manifest.text);
            int rendererCount = prefab.GetComponentsInChildren<MeshRenderer>(true).Length;
            if (data == null || data.count < 1 || data.indices?.Length != rendererCount ||
                data.scaleOffsets?.Length != rendererCount) return false;
            var maps = new List<LightmapData>(LightmapSettings.lightmaps);
            var indices = new int[data.count];
            for (int i = 0; i < data.count; i++)
            {
                var color = Resources.Load<Texture2D>(DaylightResource + "Color" + i);
                if (color == null) return false;
                int index = maps.FindIndex(map => map.lightmapColor == color);
                if (index < 0)
                {
                    index = maps.Count;
                    maps.Add(new LightmapData { lightmapColor = color });
                }
                indices[i] = index;
            }
            var instance = Instantiate(prefab, parent, false);
            LightmapSettings.lightmaps = maps.ToArray();
            var renderers = instance.GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                int index = data.indices[i];
                if (index < 0 || index >= indices.Length) continue;
                renderers[i].lightmapIndex = indices[index];
                renderers[i].lightmapScaleOffset = data.scaleOffsets[i];
            }
            return true;
        }

        private void DestroyThemeRoot()
        {
            if (_themeRoot != null)
            {
                _themeRoot.SetActive(false);
                if (Application.isPlaying) Destroy(_themeRoot);
                else DestroyImmediate(_themeRoot);
                _themeRoot = null;
            }
            for (int i = 0; i < _allocatedAssets.Count; i++)
            {
                var asset = _allocatedAssets[i];
                if (asset == null) continue;
                if (Application.isPlaying) Destroy(asset);
                else DestroyImmediate(asset);
            }
            _allocatedAssets.Clear();
        }

        private static void AssignStudioLayer(GameObject root)
        {
            int layer = LayerMask.NameToLayer("Studio");
            if (layer < 0 || root == null) return;
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                t.gameObject.layer = layer;
        }

        private void LateUpdate() => SyncVisibilityState(force: false);

        private void OnDestroy()
        {
            HookCaptureScope(false);
            DestroyThemeRoot();
            if (Instance == this) Instance = null;
        }
    }
}
