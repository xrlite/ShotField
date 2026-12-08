#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;
using ShotField.Core;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 江南石拱桥 SGS GLB 双尺度原型：稳定 ID 载入、1:20(0.05)/1:1(1.0) 尺度同步不漂移、
    /// 保存后冷重开恢复变换。复用 RuntimeGltfImporter 与 TabletopDirector，不破坏 SC01_Main。
    /// </summary>
    public sealed class JiangnanBridgePrototype : MonoBehaviour
    {
        public const string AssetId = "jiangnan_bridge_v01";
        private const string EnabledKey = "ShotField.JiangnanBridgePrototype.Enabled";
        private const string PathKey = "ShotField.JiangnanBridgePrototype.Path";
        private static bool Enabled => EditorPrefs.GetBool(EnabledKey, false);

        [MenuItem("ShotField/实验/启用江南桥原型")]
        private static void EnablePrototype()
        {
            var path = EditorUtility.OpenFilePanel("选择江南桥 GLB", "", "glb");
            if (string.IsNullOrEmpty(path)) return;
            EditorPrefs.SetString(PathKey, path);
            EditorPrefs.SetBool(EnabledKey, true);
            if (Application.isPlaying) Bootstrap();
        }

        [MenuItem("ShotField/实验/停用江南桥原型")]
        private static void DisablePrototype()
        {
            EditorPrefs.SetBool(EnabledKey, false);
            if (_instance != null && _instance._bridge != null) _instance._bridge.SetActive(false);
        }
        private const float MiniScale = 0.05f;
        private static JiangnanBridgePrototype _instance;
        private GameObject _bridge;
        private Vector3 _baseScale;   // 1:1 归一化缩放
        private Vector3 _worldPos;    // 1:1 世界位置（同步基准，防漂移）
        private Quaternion _worldRot;
        private TabletopDirector _td;
        private bool _restored;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => _instance = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (ShotField.Core.SpatialSceneGate.IsSpatialScene()) return;
            if (Enabled && _instance == null) new GameObject("JiangnanBridgePrototype").AddComponent<JiangnanBridgePrototype>();
        }

        private void Awake() => _instance = this;

        /// <summary>载入桥 GLB（稳定 ID），记录 1:1 基准变换。已载入则复用。</summary>
        public static GameObject EnsureImported()
        {
            if (!Enabled || _instance == null) return null;
            var glbPath = EditorPrefs.GetString(PathKey);
            if (!File.Exists(glbPath)) return null;
            if (_instance._bridge != null) return _instance._bridge;
            var td = Object.FindAnyObjectByType<TabletopDirector>();
            Vector3 anchor = td != null ? td.TabletopAnchor.position : new Vector3(0f, 0.88f, 3f);
            Vector3 p = anchor + new Vector3(0.6f, 0f, 0f);
            RuntimeAssetReconciliation rec;
            var model = RuntimeGltfImporter.Import(glbPath, null, p, out rec, 1.5f, AssetId);
            if (model == null) return null;
            _instance._bridge = model;
            _instance._baseScale = model.transform.localScale;
            _instance._worldPos = model.transform.position;
            _instance._worldRot = model.transform.rotation;
            Debug.Log($"[BridgeProto] imported id={AssetId} measured={rec.measured} baseScale={_instance._baseScale.ToString("F3")} pos={_instance._worldPos.ToString("F3")}");
            return model;
        }

        private void Update()
        {
            if (!Enabled) return;
            if (_td == null) _td = Object.FindAnyObjectByType<TabletopDirector>();
            if (!_restored && WelcomeHubProjectState.CurrentMode == LaunchEntryMode.ContinueProject)
            {
                _restored = true;
                TryRestore();
            }
            if (_bridge == null || _td == null) return;
            var composer = Object.FindAnyObjectByType<TabletopSetComposer>();
            bool allowInScope = composer != null && composer.CurrentScope != TabletopScope.Interior;
            if (_bridge.activeSelf != allowInScope) _bridge.SetActive(allowInScope);
            if (!allowInScope) return;
            bool mini = _td.currentMode == TabletopDirector.ScaleMode.TabletopMini;
            float f = mini ? MiniScale : 1f;
            _bridge.transform.localScale = _baseScale * f;
            Vector3 anchor = _td.TabletopAnchor.position;
            _bridge.transform.position = mini ? anchor + (_worldPos - anchor) * MiniScale : _worldPos;
            _bridge.transform.rotation = _worldRot;
        }

        /// <summary>保存 1:1 基准变换到 persistentDataPath（不进包不进 git）。</summary>
        public static void SaveTransform()
        {
            if (_instance == null || _instance._bridge == null) return;
            var st = new BridgeState { pos = _instance._worldPos, rot = _instance._worldRot, scale = _instance._baseScale };
            File.WriteAllText(SavePath(), JsonUtility.ToJson(st));
            Debug.Log("[BridgeProto] saved transform " + JsonUtility.ToJson(st));
        }

        private void TryRestore()
        {
            if (!File.Exists(SavePath())) return;
            var st = JsonUtility.FromJson<BridgeState>(File.ReadAllText(SavePath()));
            EnsureImported();
            if (_bridge == null) return;
            _worldPos = st.pos; _worldRot = st.rot; _baseScale = st.scale;
            _bridge.transform.SetPositionAndRotation(_worldPos, _worldRot);
            _bridge.transform.localScale = _baseScale;
            Debug.Log($"[BridgeProto] restored pos={_worldPos.ToString("F3")} rot={_worldRot.eulerAngles.ToString("F1")} scale={_baseScale.ToString("F3")}");
        }

        public static GameObject Bridge => _instance != null ? _instance._bridge : null;
        private static string SavePath() => Path.Combine(Application.persistentDataPath, "jiangnan_bridge_state.json");

        [System.Serializable]
        private class BridgeState { public Vector3 pos; public Quaternion rot; public Vector3 scale; }
    }
}
#endif
