using ShotField.Studio;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 用现有沙盘代理根生成可读的 1:20 微缩片场：地面、墙、门与核心家具。
    /// 只新增运行时 primitive，不改场景资产、不加载外部模型、不伪造资产对账数据。
    /// </summary>
    [DefaultExecutionOrder(-400)]
    public sealed partial class TabletopSetComposer : MonoBehaviour
    {
        private static readonly Color FloorColor = new Color(0.18f, 0.17f, 0.17f, 1f);
        private static readonly Color WallColor = new Color(0.11f, 0.11f, 0.13f, 1f);
        private static readonly Color SofaColor = new Color(0.84f, 0.80f, 0.72f, 1f);
        private static readonly Color WoodColor = new Color(0.32f, 0.22f, 0.15f, 1f);
        private static readonly Color GoldColor = new Color(0.86f, 0.70f, 0.36f, 1f);
        private static readonly Color PlantColor = new Color(0.20f, 0.38f, 0.26f, 1f);

        // 中性模式下要一并隐藏的「客厅房间」构件。
        // MiniSet_Floor 原本不在清单里 → 中性模式下地板仍在（顶 0.8980，比台面高 8 mm），
        // 网格放台面上必被埋、压在它上面又显得"房间里铺了张网"。"中性空台面"应连地板一起让位。
        private static readonly string[] LivingRoomItems =
        {
            "MiniSet_Floor", "MiniSet_BackWall", "MiniSet_LeftWall", "MiniSet_Door", "MiniSet_Sofa",
            "MiniSet_SofaBack", "MiniSet_CoffeeTable", "MiniSet_Cabinet", "MiniSet_Plant"
        };

        private Transform _root;
        private GameObject _genericGrid;
        private bool _preserveCastOnUnfold;

        // 台面中心（本地单位，×0.05 才是米）。八角网格一直用它定位；
        // 两套白模 2026-12-01 起也用它 —— 否则套件与网格偏心 (1.5,0.5) 本地 = 7.5 cm / 2.5 cm。
        public const float GridCenterX = 1.5f;
        public const float GridCenterZ = 0.5f;

        public int BuiltCount { get; private set; }
        public bool IsNonInteriorScope { get; private set; }
        public TabletopScope CurrentScope { get; private set; } = TabletopScope.Neutral;

        /// <summary>B6：底座三态统一入口。Interior/Street/Neutral 互斥，全部走运行时 SetActive。</summary>
        public static void SetScope(TabletopScope scope)
        {
            var composer = FindAnyObjectByType<TabletopSetComposer>();
            if (composer != null) composer.ApplyScope(scope);
        }

        /// <summary>兼容旧调用点：布尔只能表达"室内/非室内"，非室内一律给中性网格。</summary>
        public static void SetNonInteriorScope(bool nonInterior)
            => SetScope(nonInterior ? TabletopScope.Neutral : TabletopScope.Interior);

        private void Awake()
        {
            var director = GetComponent<TabletopDirector>();
            if (director == null) director = FindAnyObjectByType<TabletopDirector>();
            if (director == null || director.tabletopProxyRoot == null) return;

            _root = director.tabletopProxyRoot;
            var root = _root;
            root.localPosition = new Vector3(-0.075f, 0.016f, -0.025f);
            foreach (var follower in root.GetComponentsInChildren<TabletopProxyFollower>(true))
                follower.gameObject.SetActive(true);
            // 2026-11-29（桌面与沙盘对齐轮）：**不再运行时造房间**。
            // 原 Awake 里调 BuildRoom() 用 CreateBox 另建一整套 0.386 m 房间（地板/墙/门/沙发/
            // 茶几/柜/植物/金边 10 件），而大厅本来就有 DirectorTable + HallEnvironment，
            // 属于重复制造轮子。客厅语义统一交回场景里已有的 MiniSet_Living（SceneOrbBuilder 生成）。
            // 中性模式只留测量网格 GenericGrid，应用内不再生成任何 MiniSet_* 房间对象。
            var living = root.Find("MiniSet_Living");
            if (living != null)
            {
                var cutaway = living.GetComponent<TabletopRoomCutaway>();
                if (cutaway == null) cutaway = living.gameObject.AddComponent<TabletopRoomCutaway>();
                cutaway.BindObserver(director.observerCamera);
                cutaway.AddWall(living.Find("MiniSet_LeftWall"), Vector3.left);
                cutaway.AddWall(living.Find("MiniSet_BackWall"), Vector3.forward);
            }
            ApplyScope(WelcomeHubProjectState.CurrentScope);
        }



        /// <summary>World Orb 展开非室内舞台时保留活跃演员可见。</summary>
        public void SetPreserveCastForUnfold(bool preserve) => _preserveCastOnUnfold = preserve;

        public void ApplyScope(TabletopScope scope)
        {
            CurrentScope = scope;
            IsNonInteriorScope = scope != TabletopScope.Interior;
            if (_root == null) return;
            var living = _root.Find("MiniSet_Living");
            if (living != null) living.gameObject.SetActive(scope == TabletopScope.Interior);
            var street = _root.Find("MiniSet_Street");
            if (street != null) street.gameObject.SetActive(scope == TabletopScope.Street);
            var space = EnsureSet(TabletopScope.Space);
            if (space != null) space.SetActive(scope == TabletopScope.Space);
            var cloud = EnsureSet(TabletopScope.Cloud);
            if (cloud != null) cloud.SetActive(scope == TabletopScope.Cloud);
            if (scope == TabletopScope.Neutral && _genericGrid == null) _genericGrid = BuildGenericGrid(_root);
            if (_genericGrid != null) _genericGrid.SetActive(scope == TabletopScope.Neutral);
            ApplyTheme(scope);
            if (_actorBudget == null) _actorBudget = FindAnyObjectByType<TabletopActorBudget>();
            int prevBudget = _actorBudget != null ? _actorBudget.maxVisibleInTabletop : 2;
            ApplyActorVisibilityForScope(scope);
            if (_preserveCastOnUnfold && scope != TabletopScope.Interior && _actorBudget != null &&
                _actorBudget.maxVisibleInTabletop == 0)
            {
                _actorBudget.maxVisibleInTabletop = Mathf.Max(2, prevBudget);
                ApplyTabletopBudget();
            }
            DirectorCutaway.Instance?.Rebuild();
        }

        /// <summary>兼容旧调用点：布尔表达不了三态，非室内一律给中性。</summary>
        public void ApplyScope(bool nonInterior)
            => ApplyScope(nonInterior ? TabletopScope.Neutral : TabletopScope.Interior);

        private static GameObject BuildGenericGrid(Transform root)
        {
            var existing = root.Find("MiniSet_GenericGrid");
            if (existing != null) return existing.gameObject;
            var grid = new GameObject("MiniSet_GenericGrid");
            grid.transform.SetParent(root, false);
            // 中性灰（HSV 饱和度 = (0.62-0.59)/0.62 = 0.048 ≤ 0.05）。原为暖金 (0.79,0.66,0.38)
            // 会读成"客厅家具配色"，中性空台面要的是无倾向的测量网格。
            var lineColor = new Color(0.62f, 0.605f, 0.59f, 1f);
            // ── 正八边形（本轮改：方形四角出界 → 八角贴合圆形台面）──
            // 台面真实直径 = Cylinder mesh 1.0 × localScale 0.64 = **0.640 m**（不是 0.781，
            // 那个数是静态批次污染的 AABB）。方形 0.74 的对角线 1.046 m，四角必然出界 0.13 m。
            // 八边形外接圆直径取 **0.70 m**（满足 ≥0.7 判据），对边距 = 0.70×cos(22.5°) = 0.6466 m，
            // 只比台面 0.640 每边多 3.3 mm —— 视觉上基本贴边，四角不再飞出去。
            // 面积代价：八角 0.505 m² vs 方 0.74 的 0.548 m² = **-7.8%**（vs 内切方形的 -63% 小得多）。
            // 8 条边 + 内部 2×2 参考线 = 12 个 renderer（原方形是 14 个，DC 不增反降）。
            // 高度 local y = -0.03 → 世界 0.8905（台面顶 0.8900 上方 0.5 mm）。
            const float gridY = -0.03f;
            const float R = 7.0f;              // 外接圆半径 local：7.0 × 0.05 = 0.35 m → 直径 0.70 m
            const float apothem = R * 0.9238795f;   // R×cos(22.5°)
            const float sideLen = 2f * R * 0.3826834f;  // 2R×sin(22.5°)
            const float centerX = GridCenterX, centerZ = GridCenterZ;
            for (int i = 0; i < 8; i++)
            {
                float deg = 22.5f + i * 45f;
                float rad = deg * Mathf.Deg2Rad;
                var pos = new Vector3(centerX + Mathf.Cos(rad) * apothem, gridY, centerZ + Mathf.Sin(rad) * apothem);
                // 边长沿切线方向 = 径向旋转 90°
                var rot = Quaternion.Euler(0f, -(deg + 90f), 0f);
                CreateBox(grid.transform, $"OctEdge_{i}", pos,
                    new Vector3(sideLen, 0.024f, 0.04f), lineColor, 0.5f, 0.3f, rot);
            }
            // 内部 2×2 参考线（跨度取对边距的 62%，确保不碰八边形边）
            float inner = apothem * 1.24f;
            for (int i = -1; i <= 1; i += 2)
            {
                CreateBox(grid.transform, $"GridX_{i}", new Vector3(centerX, gridY, centerZ + i * inner * 0.31f),
                    new Vector3(inner, 0.024f, 0.04f), lineColor, 0.5f, 0.3f);
                CreateBox(grid.transform, $"GridZ_{i}", new Vector3(centerX + i * inner * 0.31f, gridY, centerZ),
                    new Vector3(0.04f, 0.024f, inner), lineColor, 0.5f, 0.3f);
            }
            return grid;
        }

        private static void CreateBox(Transform root, string name, Vector3 position, Vector3 size, Color color,
            float smoothness = 0.35f, float metallic = 0.05f, Quaternion? rotation = null)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(root, false);
            go.transform.localPosition = position;
            if (rotation.HasValue) go.transform.localRotation = rotation.Value;
            go.transform.localScale = size;
            var collider = go.GetComponent<Collider>();
            if (collider != null) Object.Destroy(collider);
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var material = new Material(shader) { color = color };
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
            if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", metallic);
            go.GetComponent<Renderer>().sharedMaterial = material;
        }
    }
}
