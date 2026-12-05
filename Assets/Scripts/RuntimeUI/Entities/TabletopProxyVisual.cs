using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 沙盘代理的视觉体。三件事：程序化人形、prefab 优先、运行时替换。
    ///
    /// 尺度要点：代理挂在 ActorTabletopProxy 下（localScale 0.05），
    /// 所以本类里一律用**真实尺度**（1.7 m 身高）建模，交给父级缩放到 8.5 cm，
    /// 不要再自己乘 0.05，否则会缩两次变成 4 mm。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed partial class TabletopProxyVisual : MonoBehaviour
    {
        [Header("来源")]
        [Tooltip("优先使用的 prefab。为空则回退程序化人形。")]
        public GameObject visualPrefab;
        public EntityKind kind = EntityKind.Person;

        [Header("程序化人形（7 头身）")]
        [Tooltip("真实身高，米。1.7 m 经父级 0.05 缩放后 = 8.5 cm。")]
        public float realHeight = 1.7f;
        [Tooltip("头顶数，用于推导各部比例。")]
        public float headCount = 7f;
        public Color bodyColor = new Color(0.72f, 0.70f, 0.66f, 1f);

        private Transform _visualRoot;
        /// <summary>步态驱动的部件节点（枢轴在髋/肩，旋转即摆动）。</summary>
        public Transform LegL, LegR, ArmL, ArmR, BodyRoot;
        private GameObject _current;
        private Material _sharedMat;

        /// <summary>当前视觉体（程序化或 prefab 或 gltf）。</summary>
        public GameObject Current => _current;

        private void Awake() => Rebuild();

        /// <summary>按当前配置重建视觉体。prefab 优先，没有就程序化。</summary>
        public void Rebuild()
        {
            if (visualPrefab != null) ReplaceWith(Instantiate(visualPrefab));
            else ReplaceWith(BuildHumanoid());
        }

        /// <summary>
        /// 程序化人形：头 + 颈 + 躯干 + 双臂 + 双腿，**保留为独立子 Transform**。
        /// 上一版合并成单 mesh 是为了省 DC，但那样没有可驱动的腿/臂节点，步态无从下手；
        /// 现在改为分件 + 7 份共享 mesh（所有代理复用同一批 Mesh 资源，不按代理新建）。
        /// </summary>
        public GameObject BuildHumanoid()
        {
            float h = Mathf.Max(0.2f, realHeight);
            float head = h / Mathf.Max(1f, headCount);       // 头高
            float legH = head * 3f;                          // 腿 3 头
            float torsoH = h - legH - head;                   // 躯干吃掉剩余（含颈）
            float bodyW = head * 1.5f;                        // 肩宽 ≈ 1.5 头
            float bodyD = head * 0.8f;
            float limb = head * 0.42f;
            float armL = torsoH * 0.92f;
            float legW = head * 0.55f;

            var root = DontSaveMarker.New("HumanoidVisual");
            var mat = BodyMaterial();

            // 腿：枢轴放在髋（顶部），这样旋转才是"摆动"而不是"整体平移"
            float hipY = legH;
            LegL = MakePart(root.transform, "LegL", mat,
                pivot: new Vector3(-legW * 0.58f, hipY, 0f),
                size: new Vector3(limb, legH, limb), offsetY: -legH * 0.5f);
            LegR = MakePart(root.transform, "LegR", mat,
                pivot: new Vector3(legW * 0.58f, hipY, 0f),
                size: new Vector3(limb, legH, limb), offsetY: -legH * 0.5f);

            // 躯干（会整体做上下起伏）
            BodyRoot = new GameObject("BodyRoot").transform;
            BodyRoot.SetParent(root.transform, false);
            BodyRoot.localPosition = new Vector3(0f, hipY, 0f);

            MakePart(BodyRoot, "Torso", mat,
                pivot: new Vector3(0f, torsoH * 0.36f, 0f),
                size: new Vector3(bodyW, torsoH * 0.72f, bodyD), offsetY: 0f);
            MakePart(BodyRoot, "Neck", mat,
                pivot: new Vector3(0f, torsoH * 0.86f, 0f),
                size: new Vector3(head * 0.42f, torsoH * 0.28f, head * 0.42f), offsetY: 0f);
            MakePart(BodyRoot, "Head", mat,
                pivot: new Vector3(0f, torsoH + head * 0.5f, 0f),
                size: new Vector3(head * 0.9f, head, head * 0.9f), offsetY: 0f);

            // 臂：枢轴在肩
            float shoulderY = torsoH * 0.86f;
            ArmL = MakePart(BodyRoot, "ArmL", mat,
                pivot: new Vector3(-bodyW * 0.62f, shoulderY, 0f),
                size: new Vector3(limb, armL, limb), offsetY: -armL * 0.5f);
            ArmR = MakePart(BodyRoot, "ArmR", mat,
                pivot: new Vector3(bodyW * 0.62f, shoulderY, 0f),
                size: new Vector3(limb, armL, limb), offsetY: -armL * 0.5f);

            DontSaveMarker.Mark(root);   // 分件建完后递归补标，防烘进场景
            return root;
        }

        /// <summary>
        /// 建一个部件：父节点放在 pivot（髋/肩），几何体挂在子节点 Geo 上并沿 y 偏移 offsetY。
        /// 这样旋转父节点 = 绕髋/肩摆动，而不是整体平移。
        /// </summary>
        private static Transform MakePart(Transform parent, string name, Material mat,
            Vector3 pivot, Vector3 size, float offsetY)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pivot;

            var geo = new GameObject("Geo");
            geo.transform.SetParent(go.transform, false);
            geo.layer = LayerMask.NameToLayer("Ignore Raycast");
            geo.transform.localPosition = new Vector3(0f, offsetY, 0f);
            geo.AddComponent<MeshFilter>().sharedMesh = SharedBox(size);
            geo.AddComponent<MeshRenderer>().sharedMaterial = mat;
            var collider = geo.AddComponent<BoxCollider>();
            collider.size = size;
            collider.isTrigger = true;
            return go.transform;
        }

        private static readonly System.Collections.Generic.Dictionary<string, Mesh> BoxCache
            = new System.Collections.Generic.Dictionary<string, Mesh>();

        /// <summary>按尺寸缓存单位 box mesh，避免每个代理新建。</summary>
        private static Mesh SharedBox(Vector3 size)
        {
            string key = size.x.ToString("F3") + "x" + size.y.ToString("F3") + "x" + size.z.ToString("F3");
            if (BoxCache.TryGetValue(key, out var m) && m != null) return m;
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            m = Object.Instantiate(cube.GetComponent<MeshFilter>().sharedMesh);
            Object.DestroyImmediate(cube);
            m.name = "Box_" + key;
            // 把顶点缩放到目标尺寸（mesh 层面缩放，Transform 保持 identity，便于旋转）
            var v = m.vertices;
            for (int i = 0; i < v.Length; i++) v[i] = Vector3.Scale(v[i], size);
            m.vertices = v;
            m.RecalculateNormals();
            m.RecalculateBounds();
            BoxCache[key] = m;
            return m;
        }

        /// <summary>三份共享材质里的「人形本体」那一份，不按代理数量克隆。</summary>
        private Material BodyMaterial()
        {
            if (_sharedMat != null) return _sharedMat;
            var sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            _sharedMat = new Material(sh) { name = "MAT_ProxyBody" };
            _sharedMat.SetColor("_BaseColor", bodyColor);
            if (_sharedMat.HasProperty("_Smoothness")) _sharedMat.SetFloat("_Smoothness", 0.15f);
            return _sharedMat;
        }

        private void OnDestroy()
        {
            if (_sharedMat != null) Destroy(_sharedMat);
        }
    }
}
