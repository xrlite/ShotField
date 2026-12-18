// V5 沙盘参数化实体宿主：把 V5ParametricMeshCore 生成的三角网格落到沙盘舞台内，
// 供手边属性卡（V5ObjectInspectorCard）实时调倒角 / 挤出 / 尺寸 / 阵列 / 镜像 / 三级磁吸 / 色板换色。
// 只产出标准 Unity Mesh + 已登记的标准材质槽（Sp01RailGfx.BlockMaterial），不使用材质属性块；
// 不在 Awake 里实例化任何 GameObject，网格与组件由显式构造 / Start 后的方法创建。

using System.Collections.Generic;
using UnityEngine;

namespace ShotField.SP01.V5
{
    public sealed class V5ParametricEntity : MonoBehaviour
    {
        public V5ParametricSpec spec = new V5ParametricSpec();
        public string colorHex = "#C9A961";
        public bool locked;
        public string displayName = "参数体";

        static readonly float[] kBevels = { 0f, 0.01f, 0.02f, 0.04f };
        static readonly float[] kExtrudes = { 0f, 0.06f, 0.14f, 0.24f };
        static readonly float[] kScaleSteps = { 1f, 1.2f, 1.45f, 0.85f };
        static readonly int[] kArrays = { 1, 2, 3 };

        int m_BevelIndex, m_ExtrudeIndex, m_ScaleIndex, m_ArrayIndex;
        Vector3 m_BaseSize;
        bool m_HasBase;
        V5ParametricMeshResult m_Result;
        Mesh m_Mesh;
        MeshFilter m_Filter;
        MeshRenderer m_Renderer;
        BoxCollider m_Collider;
        Sp01Piece m_Piece;

        public V5ParametricMeshResult LastResult => m_Result;
        public string MeshId => m_Result != null ? m_Result.meshId : "";
        public string EntityId => Piece != null ? Piece.pieceId : "";
        public Color CurrentColor => V5SpatialKit.ParseColor(colorHex, V5SpatialKit.Gold);
        public float ScaleFactor => m_HasBase && m_BaseSize.x > 1e-4f ? spec.sizeX / m_BaseSize.x : 1f;
        public Sp01Piece Piece
        {
            get
            {
                if (m_Piece == null) m_Piece = GetComponent<Sp01Piece>();
                return m_Piece;
            }
        }

        void Awake()
        {
            // 只缓存已存在组件，不创建任何物体。
            m_Filter = GetComponent<MeshFilter>();
            m_Renderer = GetComponent<MeshRenderer>();
            m_Collider = GetComponent<BoxCollider>();
            m_Piece = GetComponent<Sp01Piece>();
        }

        /// <summary>显式构造：所有组件先挂好，再 AddComponent，不依赖 Awake 建对象。</summary>
        public static V5ParametricEntity Create(Transform stage, string name, string pieceId, V5ParametricSpec initialSpec,
            Color color, Vector3 basePosition, float yawDeg = 0f)
        {
            var go = new GameObject(string.IsNullOrEmpty(name) ? "V5参数体" : name);
            if (stage != null) go.transform.SetParent(stage, false);
            go.layer = 0;
            go.AddComponent<MeshFilter>();
            go.AddComponent<MeshRenderer>();
            go.AddComponent<BoxCollider>();
            var piece = go.AddComponent<Sp01Piece>();
            piece.pieceId = string.IsNullOrEmpty(pieceId) ? "user.prop.v5_" + System.Guid.NewGuid().ToString("N").Substring(0, 8) : pieceId;
            var entity = go.AddComponent<V5ParametricEntity>();
            entity.displayName = !string.IsNullOrEmpty(name) ? name : "参数体";
            entity.spec = initialSpec ?? new V5ParametricSpec();
            entity.CaptureBaseSize();
            entity.colorHex = V5SpatialKit.HexOf(color);
            entity.ApplyColor(color);
            entity.PlaceAtBase(basePosition, yawDeg);
            entity.Rebuild();
            return entity;
        }

        internal Transform OutdoorView { get; private set; }

        internal void BindOutdoor(Transform view, string title, V5ParametricSpec initialSpec, string hex)
        {
            OutdoorView = view;
            m_Filter = view.GetComponent<MeshFilter>();
            m_Renderer = view.GetComponent<MeshRenderer>();
            m_Collider = view.GetComponent<BoxCollider>();
            displayName = title;
            RestoreSnapshot(initialSpec, hex, false);
        }

        void OnDestroy()
        {
            if (m_Mesh) Destroy(m_Mesh);
        }

        void CaptureBaseSize()
        {
            m_BaseSize = new Vector3(spec.sizeX, spec.sizeY, spec.sizeZ);
            m_HasBase = true;
        }

        public void PlaceAtBase(Vector3 basePos, float yawDeg)
        {
            var stage = transform.parent;
            Vector3 world = Sp01EntityRegistry.FromBase(new Vector3(basePos.x, basePos.y, basePos.z));
            transform.position = world;
            var stageRot = Sp01EntityRegistry.Stage != null ? Sp01EntityRegistry.Stage.rotation : Quaternion.identity;
            transform.rotation = stageRot * Quaternion.Euler(0f, yawDeg, 0f);
        }

        void EnsureParts()
        {
            if (m_Filter == null) m_Filter = GetComponent<MeshFilter>();
            if (m_Filter == null) m_Filter = gameObject.AddComponent<MeshFilter>();
            if (m_Renderer == null) m_Renderer = GetComponent<MeshRenderer>();
            if (m_Renderer == null) m_Renderer = gameObject.AddComponent<MeshRenderer>();
            if (m_Collider == null) m_Collider = GetComponent<BoxCollider>();
            if (m_Collider == null) m_Collider = gameObject.AddComponent<BoxCollider>();
        }

        public V5ParametricMeshResult Rebuild()
        {
            EnsureParts();
            if (spec == null) spec = new V5ParametricSpec();
            if (!m_HasBase) CaptureBaseSize();
            spec.arraySpacing = V5OutdoorKit.Contains(spec.primitive)
                ? spec.sizeX * (spec.primitive == V5MeshPrimitives.Boardwalk ? 1f : 1.08f)
                : Mathf.Max(0.12f, spec.sizeX * 0.95f);
            spec.mirrorOffset = spec.sizeX * 0.5f + (Mathf.Max(1, spec.arrayCount) - 1) * spec.arraySpacing;
            var result = V5ParametricMeshCore.Build(spec);
            if (result == null || !result.finite) return m_Result;
            m_Result = result;
            if (m_Mesh != null) Destroy(m_Mesh);
            m_Mesh = result.ToMesh();
            m_Filter.sharedMesh = m_Mesh;
            ApplyMaterial();
            Vector3 size = result.boundsSize.sqrMagnitude > 1e-8f ? result.boundsSize : Vector3.one * 0.1f;
            m_Collider.center = result.boundsCenter;
            m_Collider.size = size;
            if (Application.isMobilePlatform) Sp01DeviceMesh.Attach(m_Filter.gameObject);
            return m_Result;
        }

        void ApplyMaterial()
        {
            if (m_Renderer == null) return;
            if (spec != null && V5OutdoorKit.Contains(spec.primitive))
                m_Renderer.sharedMaterials = V5OutdoorKit.Materials(spec.primitive, CurrentColor);
            else m_Renderer.sharedMaterial = Sp01RailGfx.BlockMaterial(CurrentColor);
            m_Renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            m_Renderer.receiveShadows = true;
        }

        public void ApplyColor(Color c)
        {
            colorHex = V5SpatialKit.HexOf(c);
            ApplyMaterial();
        }

        public void ApplyColorHex(string hex)
        {
            var c = V5SpatialKit.ParseColor(hex, CurrentColor);
            ApplyColor(c);
        }

        public void CycleBevel()
        {
            m_BevelIndex = (m_BevelIndex + 1) % kBevels.Length;
            spec.bevel = kBevels[m_BevelIndex];
            Rebuild();
        }

        public void SetBevel(float value)
        {
            spec.bevel = Mathf.Max(0f, value);
            for (int i = 0; i < kBevels.Length; i++)
                if (Mathf.Abs(kBevels[i] - spec.bevel) < 1e-4f) m_BevelIndex = i;
            Rebuild();
        }

        public void CycleExtrude()
        {
            m_ExtrudeIndex = (m_ExtrudeIndex + 1) % kExtrudes.Length;
            spec.extrude = kExtrudes[m_ExtrudeIndex];
            Rebuild();
        }

        public void CycleSize()
        {
            m_ScaleIndex = (m_ScaleIndex + 1) % kScaleSteps.Length;
            float k = kScaleSteps[m_ScaleIndex];
            spec.sizeX = m_BaseSize.x * k;
            spec.sizeY = m_BaseSize.y * k;
            spec.sizeZ = m_BaseSize.z * k;
            Rebuild();
        }

        public void CycleArray()
        {
            m_ArrayIndex = (m_ArrayIndex + 1) % kArrays.Length;
            spec.arrayCount = kArrays[m_ArrayIndex];
            Rebuild();
        }

        public void ToggleMirror()
        {
            spec.mirror = !spec.mirror;
            spec.mirrorAxis = "X";
            Rebuild();
        }

        public V5SnapLevel ApplySnap(V5SnapLevel level)
        {
            if (OutdoorView)
            {
                // Outdoor dimensions and ground contact are stage-local, even while walking at 1:1.
                var p = transform.localPosition;
                if (level == V5SnapLevel.Surface)
                {
                    Physics.SyncTransforms();
                    var world = Sp01EntityRegistry.FromBase(ResolveSurface(Sp01EntityRegistry.ToBase(transform.position)));
                    p.y = transform.parent.InverseTransformPoint(world).y;
                }
                else p = V5SnapCore.Resolve(level, p, new V5SnapSettings { groundY = .018f, gridSize = .08f });
                transform.localPosition = p;
                V5WaterRippleAndBounce.Bounce(OutdoorView);
                return level;
            }
            const float GroundY = 0.018f;
            Vector3 basePos = Sp01EntityRegistry.ToBase(transform.position);
            float yaw = transform.eulerAngles.y;
            Vector3 snapped;
            switch (level)
            {
                case V5SnapLevel.Grid:
                    snapped = V5SnapCore.Resolve(V5SnapLevel.Grid,
                        new Vector3(basePos.x, GroundY, basePos.z),
                        new V5SnapSettings { groundY = GroundY, gridSize = 0.08f, gridOrigin = Vector3.zero });
                    PlaceAtBase(snapped, yaw);
                    break;
                case V5SnapLevel.Surface:
                    snapped = ResolveSurface(basePos);
                    PlaceAtBase(snapped, yaw);
                    break;
                default:
                    snapped = V5SnapCore.Resolve(V5SnapLevel.Ground, basePos, new V5SnapSettings { groundY = GroundY });
                    PlaceAtBase(snapped, yaw);
                    break;
            }
            return level;
        }

        Vector3 ResolveSurface(Vector3 basePos)
        {
            Vector3 world = transform.position;
            Vector3 origin = world + Vector3.up * 0.45f;
            RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, 1.2f, ~0, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            for (int i = 0; i < hits.Length; i++)
            {
                var col = hits[i].collider;
                if (col == null || col.gameObject == gameObject || col.transform.IsChildOf(transform)) continue;
                if (col.gameObject.layer == 5) continue;
                if (col.GetComponentInParent<Sp01Piece>() is Sp01Piece p && p.pieceId != null && p.pieceId.StartsWith("ACT_")) continue;
                Vector3 hitBase = Sp01EntityRegistry.ToBase(hits[i].point);
                Vector3 snapped = V5SnapCore.SnapToSurface(
                    new Vector3(basePos.x, hitBase.y, basePos.z), hitBase, Vector3.up, 0f);
                return new Vector3(basePos.x, snapped.y, basePos.z);
            }
            if (OutdoorView)
                return Sp01EntityRegistry.ToBase(transform.parent.TransformPoint(new Vector3(
                    transform.localPosition.x, .018f, transform.localPosition.z)));
            return new Vector3(basePos.x, 0.018f, basePos.z);
        }

        public string Summary()
        {
            int v = m_Result != null ? m_Result.vertexCount : 0;
            int t = m_Result != null ? m_Result.triangleCount : 0;
            return $"v={v} t={t}";
        }

        public V5ParametricSpec CloneSpec() => spec != null ? JsonUtility.FromJson<V5ParametricSpec>(JsonUtility.ToJson(spec)) : new V5ParametricSpec();

        public void RestoreSnapshot(V5ParametricSpec snapshot, string hex, bool isLocked)
        {
            if (snapshot != null)
            {
                spec = JsonUtility.FromJson<V5ParametricSpec>(JsonUtility.ToJson(snapshot));
                CaptureBaseSize();
                m_BevelIndex = NearestIndex(kBevels, spec.bevel);
                m_ExtrudeIndex = NearestIndex(kExtrudes, spec.extrude);
                m_ArrayIndex = 0;
                for (int i = 0; i < kArrays.Length; i++) if (kArrays[i] == spec.arrayCount) m_ArrayIndex = i;
                m_ScaleIndex = 0;
            }
            colorHex = hex ?? colorHex;
            locked = isLocked;
            ApplyMaterial();
            Rebuild();
        }

        static int NearestIndex(float[] values, float v)
        {
            int best = 0;
            float d = float.MaxValue;
            for (int i = 0; i < values.Length; i++)
            {
                float cur = Mathf.Abs(values[i] - v);
                if (cur < d) { d = cur; best = i; }
            }
            return best;
        }
    }
}
