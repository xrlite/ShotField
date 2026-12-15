// SP01 微缩世界生成器：运行时把一座「桌上一座片场」摆出来，不依赖外部模型。
//
// 视觉口径（本轮）：明亮通透、暖米白 × 炭黑 × 少量金；
//   台面是唯一的大面，道具靠高度差与材质差分层，避免棋盘格与按钮墙。
//
// 边界：只生成几何 + 材质 + 灯光，不做交互（Sp01PointerInput）、不写盘（Sp01LayoutStore）。
//       几何走 Unity 内建 primitive，材质运行时创建，不往工程里塞 .mat / .fbx。

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering;

namespace ShotField.SP01
{
    [DisallowMultipleComponent]
    public sealed partial class Sp01World : MonoBehaviour
    {
        [Tooltip("进入播放后自动生成；关掉则只保留手摆内容")]
        public bool buildOnAwake = true;

        [Tooltip("台面尺寸（米，Stage 本地）")]
        public Vector2 tabletop = new Vector2(1.30f, 0.90f);

        Transform m_Root;
        Material mMilky, mCharcoal, mSand, mGold, mMoss, mSelected, mGround;
        readonly List<Sp01Piece> m_Pieces = new List<Sp01Piece>();

        public IReadOnlyList<Sp01Piece> Pieces => m_Pieces;

        void Awake()
        {
            if (buildOnAwake) Build();
            if (GetComponent<Sp01AmbientPolicy>() == null) gameObject.AddComponent<Sp01AmbientPolicy>();
        }

        void Start()
        {
            // 旧的世界面板由 ScaleRig 在 Awake 里重新激活（它属 sandbox-only 名单），
            // 这里在全部 Awake 之后把它收起来：本轮口径是「世界是主体，UI 按任务出现」。
            var stage = transform.parent;
            var panel = stage != null ? stage.Find("SpatialPanel") : null;
            if (panel != null && panel.gameObject.activeSelf)
            {
                panel.gameObject.SetActive(false);
                Debug.Log("[SP01] legacy SpatialPanel hidden");
            }

            // 先补沙盘侧身体（1:1 真身在 FullScale 下未铺开的三件道具），再套存档，
            // 否则存档里的基准位姿只能落到真身上，沙盘里仍然看不见。
            Sp01EntityRegistry.SpawnMissingMirrors();

            // 存档里的摆位要在物件生成之后才套得上。
            var input = GetComponent<Sp01PointerInput>();
            if (input != null && input.applySavedOnStart) input.ApplySaved();
        }

        public void Build()
        {
            if (m_Root != null) return;

            m_Root = new GameObject("Sp01World").transform;
            m_Root.SetParent(transform, false);

            BuildMaterials();
            BuildTabletop();

            AddBox("Mountain", "mountain", new Vector3(-0.36f, 0.06f, 0.04f), new Vector3(0.24f, 0.12f, 0.20f), mSand);
            AddCylinder("Tower", "tower", new Vector3(-0.36f, 0.17f, 0.03f), new Vector3(0.038f, 0.10f, 0.038f), mCharcoal);
            AddCapsule("Figure", "figure", new Vector3(0.04f, 0.09f, 0.24f), new Vector3(0.06f, 0.09f, 0.06f), mCharcoal);
            AddCylinder("TreeTrunk", "tree", new Vector3(-0.14f, 0.10f, -0.26f), new Vector3(0.016f, 0.055f, 0.016f), mCharcoal);
            AddSphere("TreeCrown", "treecrown", new Vector3(-0.14f, 0.18f, -0.26f), 0.095f, mMoss);
            AddBox("Stele", "stele", new Vector3(0.30f, 0.10f, -0.20f), new Vector3(0.075f, 0.20f, 0.018f), mMilky);
            AddSphere("Crystal", "crystal", new Vector3(0.30f, 0.065f, 0.14f), 0.055f, mGold);

            SetupLighting();
            Debug.Log($"[SP01] world built pieces={m_Pieces.Count} tabletop={tabletop.x}x{tabletop.y}");
        }

        void BuildMaterials()
        {
            mMilky = Make("SP01_Milky", new Color(0.88f, 0.85f, 0.79f), 0.05f, 0.30f);
            mCharcoal = Make("SP01_Charcoal", new Color(0.13f, 0.13f, 0.14f), 0.0f, 0.32f);
            mSand = Make("SP01_Sand", new Color(0.76f, 0.70f, 0.61f), 0.0f, 0.22f);
            mGold = Make("SP01_Gold", new Color(0.82f, 0.66f, 0.34f), 0.85f, 0.55f);
            mMoss = Make("SP01_Moss", new Color(0.42f, 0.50f, 0.42f), 0.0f, 0.18f);
            mSelected = Make("SP01_Selected", new Color(0.95f, 0.80f, 0.42f), 0.3f, 0.6f);
            mGround = Make("SP01_Ground", new Color(0.70f, 0.68f, 0.64f), 0.0f, 0.12f);
        }

        // 按设备端真实激活管线选 shader：打包后 Quality 档位未必继承 URP，硬找 URP/Lit 会在 Built-in 下变洋红。
        static Shader ResolveShader()
        {
            var urp = GraphicsSettings.currentRenderPipeline != null;
            var s = urp ? Shader.Find("Universal Render Pipeline/Lit") : null;
            if (s != null && s.isSupported) return s;
            s = Shader.Find("Standard");
            if (s != null && s.isSupported) return s;
            s = Shader.Find("Universal Render Pipeline/Unlit");
            return s != null && s.isSupported ? s : Shader.Find("Sprites/Default");
        }

        static Material Make(string name, Color baseColor, float metallic, float smoothness)
        {
            var shader = ResolveShader();

            var m = new Material(shader) { name = name };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", baseColor);
            if (m.HasProperty("_Color")) m.SetColor("_Color", baseColor);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            // 设备端后端只认导出过的材质资产，运行时材质不登记就是占位块。
            Sp01DeviceMaterial.RegisterRuntime(m);
            return m;
        }

        void BuildTabletop()
        {
            // 台面顶面在 y=0：所有道具的 y 都从这个面往上量。
            var top = AddPlain("Tabletop", new Vector3(0f, -0.025f, 0f), new Vector3(tabletop.x, 0.05f, tabletop.y), mMilky);
            top.AddComponent<BoxCollider>();

            var plinth = AddPlain("Plinth", new Vector3(0f, -0.13f, 0f), new Vector3(tabletop.x * 0.90f, 0.22f, tabletop.y * 0.90f), mCharcoal);
            plinth.transform.SetParent(top.transform, true);

            // 金色的 5% 只出现在一条边上：给台面一个「有做工」的收口。
            var edge = AddPlain("GoldEdge", new Vector3(0f, 0.001f, -tabletop.y * 0.5f + 0.004f), new Vector3(tabletop.x * 0.999f, 0.002f, 0.008f), mGold);
            edge.transform.SetParent(top.transform, true);

            // 台面之下给一层浅色地台：空间感与投影都需要有「地面」，否则世界像浮在黑里。
            var ground = AddPlain("Ground", new Vector3(0f, -0.26f, 0f), new Vector3(2.4f, 0.02f, 2.4f), mGround);
            ground.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        }

        GameObject AddPlain(string name, Vector3 pos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(m_Root, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            Sp01DeviceMesh.Attach(go);
            return go;
        }

        GameObject AddPiece(string name, string id, Vector3 pos, Vector3 scale, Material mat, PrimitiveType type)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(m_Root, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            Sp01DeviceMesh.Attach(go);

            var piece = go.AddComponent<Sp01Piece>();
            piece.pieceId = id;
            piece.selectedMaterial = mSelected;
            m_Pieces.Add(piece);
            return go;
        }

        void AddBox(string name, string id, Vector3 pos, Vector3 scale, Material mat)
            => AddPiece(name, id, pos, scale, mat, PrimitiveType.Cube);

        void AddCylinder(string name, string id, Vector3 pos, Vector3 scale, Material mat)
            => AddPiece(name, id, pos, scale, mat, PrimitiveType.Cylinder);

        void AddCapsule(string name, string id, Vector3 pos, Vector3 scale, Material mat)
            => AddPiece(name, id, pos, scale, mat, PrimitiveType.Capsule);

        void AddSphere(string name, string id, Vector3 pos, float diameter, Material mat)
            => AddPiece(name, id, pos, Vector3.one * diameter, mat, PrimitiveType.Sphere);

        // ---- 灯光：一盏主光 + 一盏补光，暖米白台面靠这两盏立住层次 ----
        void SetupLighting()
        {
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.60f, 0.59f, 0.56f);
            RenderSettings.ambientIntensity = 1f;

            var keyGo = new GameObject("Sp01KeyLight");
            keyGo.transform.SetParent(m_Root, false);
            keyGo.transform.rotation = Quaternion.Euler(52f, -34f, 0f);
            var key = keyGo.AddComponent<Light>();
            key.type = LightType.Directional;
            key.color = new Color(1f, 0.97f, 0.92f);
            key.intensity = 0.95f;
            key.shadows = LightShadows.Soft;
            key.shadowStrength = 0.5f;

            var fillGo = new GameObject("Sp01FillLight");
            fillGo.transform.SetParent(m_Root, false);
            fillGo.transform.localPosition = new Vector3(0f, 0.85f, -0.15f);
            var fill = fillGo.AddComponent<Light>();
            fill.type = LightType.Point;
            fill.color = new Color(0.92f, 0.95f, 1f);
            fill.intensity = 0.9f;
            fill.range = 2.2f;
            fill.shadows = LightShadows.None;
        }
    }
}
