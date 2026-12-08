using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace ShotField.Studio
{
    /// <summary>
    /// 导演剖视（Dollhouse / Cutaway）三层可见性分离：
    /// - Physical 可见性：永不改 Collider / NavMesh / Light / SetActive。
    /// - Observer 可见性：仅在沙盘模式（或显式外景剖视）按相机渲染作用域隐藏前方挡视线墙体（带滞回）。
    /// - Shot 可见性：正式/离屏摄影机默认全墙体可见，仅应用 _shot 显式覆盖，并提供穿帮漏景感知。
    /// </summary>
    [DefaultExecutionOrder(210)]
    public sealed partial class DirectorCutaway : MonoBehaviour
    {
        public static DirectorCutaway Instance { get; private set; }

        [Tooltip("观察者方位剖视总开关；关闭或进入 1:1 后所有墙体恢复渲染。")]
        public bool ObserverCutaway = true;

        [Tooltip("显式外景剖视开关（仅测试/特殊巡检启用）；默认仅 TabletopMini 启用。")]
        public bool ExteriorInspect;

        [Tooltip("指定观察者（导演头部）；留空则用主相机。")]
        public Transform ObserverOverride;

        [Tooltip("显式指定正式机位相机（测试探针用）；留空则自动解析 ShotLibrary.ShotCamera。")]
        public Camera ShotCameraOverride;

        [Tooltip("墙体朝外法线与「墙→观察者」水平夹角余弦阈值（滞回 ±0.05）。")]
        public float HideDot = 0.25f;

        [Tooltip("保留兼容字段；重建已改为由舞台/尺度事件驱动，不再 3 秒轮询。")]
        public float RescanInterval = 3f;

        public int WallCount => _walls.Count;
        public int HiddenCount { get; private set; }
        public bool HasShotCutawayLeak { get; private set; }
        public string ShotCutawayLeakReason { get; private set; } = string.Empty;
        public event Action<bool> ShotCutawayLeakChanged;

        private const float HysteresisBand = 0.05f;
        private readonly List<WallEntry> _walls = new List<WallEntry>();
        private readonly List<ExplicitWallSpec> _explicit = new List<ExplicitWallSpec>();
        private readonly Dictionary<string, bool> _shot = new Dictionary<string, bool>(StringComparer.Ordinal);
        private readonly Dictionary<Transform, Bounds> _stageBounds = new Dictionary<Transform, Bounds>();
        private bool _isTabletopMini = true;
        private bool _tabletopModeAssigned;
        private int _captureOverrideCount;
        private static PropertyInfo _guardCapturingProp, _modeProp, _shotCamProp;
        private static FieldInfo _modeField, _shotCamField;
        private static Type _tabletopType, _shotLibType;
        private static bool _reflectionInit;
        private Component _cachedTabletop, _cachedShotLib;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot() { if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name.StartsWith("SP01")) return; EnsureInstance(); }

        public static DirectorCutaway EnsureInstance()
        {
            if (Instance != null) return Instance;
            Instance = FindAnyObjectByType<DirectorCutaway>(FindObjectsInactive.Include);
            if (Instance != null) return Instance;
            var go = new GameObject("[DirectorCutaway]");
            Instance = go.AddComponent<DirectorCutaway>();
            return Instance;
        }

        private void Awake() { Instance = this; }

        private void OnEnable()
        {
            SubscribeCameraScope();
            Rebuild();
        }

        private void OnDisable()
        {
            UnsubscribeCameraScope();
            RestoreSavedRenderers();
        }

        private void OnDestroy() { if (Instance == this) Instance = null; }

        public void SetTabletopMiniMode(bool isTabletopMini)
        {
            _isTabletopMini = isTabletopMini;
            _tabletopModeAssigned = true;
            if (!isTabletopMini) ResetObserverHidden();
            EvaluateObserverAndLeak();
        }

        public void SetCaptureVisibilityOverride(bool capturing)
        {
            _captureOverrideCount = Mathf.Max(0, _captureOverrideCount + (capturing ? 1 : -1));
        }

        public void RegisterExplicitWall(Transform owner, Transform plane, Vector3 localOutward)
        {
            if (owner == null || plane == null || localOutward.sqrMagnitude < 1e-6f) return;
            for (int i = 0; i < _explicit.Count; i++)
                if (_explicit[i].Owner == owner && _explicit[i].Plane == plane) return;
            _explicit.Add(new ExplicitWallSpec(owner, plane, localOutward.normalized));
            Rebuild();
        }

        public void UnregisterExplicitOwner(Transform owner)
        {
            if (owner == null) return;
            int removed = _explicit.RemoveAll(e => e.Owner == owner || e.Owner == null || e.Plane == null);
            if (removed > 0) Rebuild();
        }

        /// <summary>重新收集墙体（舞台切换或建筑显隐变化时由事件触发）。</summary>
        public void Rebuild()
        {
            RestoreSavedRenderers();
            _walls.Clear();
            _stageBounds.Clear();
            var seen = new HashSet<Renderer>();
            var groupMembers = new Dictionary<Transform, List<WallEntry>>();

            for (int i = _explicit.Count - 1; i >= 0; i--)
            {
                var spec = _explicit[i];
                if (spec.Owner == null || spec.Plane == null) { _explicit.RemoveAt(i); continue; }
                AddExplicitWall(spec, seen);
            }

            var all = FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include);
            for (int i = 0; i < all.Length; i++)
            {
                var r = all[i];
                if (r == null || seen.Contains(r)) continue;
                if (!IsOrientedWall(r, out var root, out var localThinAxis, out var localCenter)) continue;
                var entry = new WallEntry(r, root, null, localThinAxis, localCenter, r.gameObject.name);
                _walls.Add(entry);
                seen.Add(r);
                if (!groupMembers.TryGetValue(root, out var list)) groupMembers[root] = list = new List<WallEntry>();
                list.Add(entry);
                AddChildMullions(r.transform, entry, seen);
            }

            ComputeStageCentersAndBounds(groupMembers);
            EvaluateObserverAndLeak();
        }

        private void AddExplicitWall(ExplicitWallSpec spec, HashSet<Renderer> seen)
        {
            var renderers = spec.Plane.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                var r = renderers[i];
                if (r == null || seen.Contains(r)) continue;
                seen.Add(r);
                _walls.Add(new WallEntry(r, spec.Owner, spec.Owner, spec.LocalOutward, Vector3.zero, spec.Plane.name));
            }
        }

        private void AddChildMullions(Transform wallTf, WallEntry parentEntry, HashSet<Renderer> seen)
        {
            var children = wallTf.GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < children.Length; i++)
            {
                var child = children[i];
                if (child == null || child.transform == wallTf || seen.Contains(child)) continue;
                if (InChain(child.transform, Excluded)) continue;
                seen.Add(child);
                _walls.Add(new WallEntry(child, parentEntry.Root, wallTf, parentEntry.LocalOutward,
                    Vector3.zero, wallTf.name, parentEntry));
            }
        }

        /// <summary>镜头级拍摄可见性：强制某面墙在正式拍摄里可见 / 不可见。</summary>
        public void SetShotVisibility(string wallName, bool visible)
        {
            if (string.IsNullOrEmpty(wallName)) return;
            _shot[wallName] = visible;
            EvaluateShotCutawayLeak();
        }

        /// <summary>恢复镜头级覆盖，回到纯观察者剖视。</summary>
        public void ClearShotVisibility()
        {
            _shot.Clear();
            EvaluateShotCutawayLeak();
        }

        public bool IsShotOverridden(string wallName) => !string.IsNullOrEmpty(wallName) && _shot.ContainsKey(wallName);
    }
}
