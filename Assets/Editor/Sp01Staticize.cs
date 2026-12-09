// 把 SP01 微缩世界从「运行时生成」改成「场景里真实存在的静态物体」。
//
// 为什么必须静态：SpatialAdapter 在会话初始化时扫描场景并给物体分配后端 uid，
// 运行时才 new 出来的物体扫不到，设备端（PICO Spatial Engine 渲染）就看不见。
//
// 幂等：重复执行会重建 SP01Static 子树，不动 Stage 下的其他东西。

using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ShotField.SP01.EditorTools
{
    public static class Sp01Staticize
    {
        const string ScenePath = "Assets/Scenes/SP01_MVP.unity";
        const string MatDir = "Assets/Art/SpatialMVP/";

        static Material M(string file) => AssetDatabase.LoadAssetAtPath<Material>(MatDir + file + ".mat");

        // 设备端由 PICO Spatial Engine 渲染，只吃 URP 系材质；项目里的自定义 shader
        // （ShotField/* 等）转换不过去，会渲染成洋红。所以一律过白名单，不合格就回退。
        static Material Safe(string file, Material fallback)
        {
            var m = M(file);
            if (m == null || m.shader == null) return fallback;
            return m.shader.name.StartsWith("Universal Render Pipeline/") ? m : fallback;
        }

        public static string Bake()
        {
            var log = new System.Text.StringBuilder();

            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            if (!scene.IsValid()) return "scene open failed";

            var stage = GameObject.Find("Stage");
            if (stage == null) return "Stage not found";
            var rootT = stage.transform.Find("SP01Root");
            if (rootT == null) return "Stage/SP01Root not found";

            // 运行时生成器让位：世界已经摆在场景里了
            var world = rootT.GetComponent<Sp01World>();
            if (world != null) { world.buildOnAwake = false; log.Append("world.buildOnAwake=false; "); }

            var old = rootT.Find("SP01Static");
            if (old != null) { Object.DestroyImmediate(old.gameObject); log.Append("old SP01Static removed; "); }

            var root = new GameObject("SP01Static");
            root.transform.SetParent(rootT, false);

            var mTable = Safe("M_CaseTop", null);
            var mSide = Safe("M_CaseSide", null);
            var mFloor = Safe("M_Floor", mSide);
            var mGold = Safe("M_GoldLine", mTable);
            var mSand = Safe("M_ExhibitTop", mTable);
            var mDark = Safe("M_CaseBack", mSide);
            var mBody = Safe("M_Exhibit", mSide);
            var mMoss = Safe("M_ExhibitG", mSide);

            if (mTable == null || mSide == null) return "core material missing";

            // 台面：顶面 y=0，与运行时一致
            var table = Prim(PrimitiveType.Cube, "Tabletop", root.transform, new Vector3(0f, -0.025f, 0f), new Vector3(1.30f, 0.05f, 0.90f), mTable);
            Prim(PrimitiveType.Cube, "Plinth", root.transform, new Vector3(0f, -0.13f, 0f), new Vector3(1.17f, 0.22f, 0.81f), mSide);
            Prim(PrimitiveType.Cube, "GoldEdge", root.transform, new Vector3(0f, 0.001f, -0.446f), new Vector3(1.299f, 0.002f, 0.008f), mDark ?? mSide);
            var ground = Prim(PrimitiveType.Cube, "Ground", root.transform, new Vector3(0f, -0.26f, 0f), new Vector3(2.4f, 0.02f, 2.4f), mFloor ?? mSide);
            if (ground != null) ground.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            // 七件道具：与 Sp01World 的坐标/尺寸一一对应
            var pieces = new (string id, PrimitiveType type, Vector3 pos, Vector3 scale, Material mat, string label)[]
            {
                ("mountain",  PrimitiveType.Cube,     new Vector3(-0.36f, 0.06f, 0.04f),  new Vector3(0.24f, 0.12f, 0.20f), mSand ?? mSide, "Mountain"),
                ("tower",     PrimitiveType.Cylinder, new Vector3(-0.36f, 0.17f, 0.03f),  new Vector3(0.038f, 0.10f, 0.038f), mDark ?? mSide, "Tower"),
                ("figure",    PrimitiveType.Capsule,  new Vector3(0.04f, 0.09f, 0.24f),   new Vector3(0.06f, 0.09f, 0.06f), mBody ?? mSide, "Figure"),
                ("tree",      PrimitiveType.Cylinder, new Vector3(-0.14f, 0.10f, -0.26f), new Vector3(0.016f, 0.055f, 0.016f), mSide, "TreeTrunk"),
                ("treecrown", PrimitiveType.Sphere,   new Vector3(-0.14f, 0.18f, -0.26f), new Vector3(0.095f, 0.095f, 0.095f), mMoss ?? mSide, "TreeCrown"),
                ("stele",     PrimitiveType.Cube,     new Vector3(0.30f, 0.10f, -0.20f),  new Vector3(0.075f, 0.20f, 0.018f), mTable, "Stele"),
                ("crystal",   PrimitiveType.Sphere,   new Vector3(0.30f, 0.065f, 0.14f),  new Vector3(0.055f, 0.055f, 0.055f), mTable, "Crystal"),
            };

            foreach (var p in pieces)
            {
                var go = Prim(p.type, p.label, root.transform, p.pos, p.scale, p.mat);
                if (go == null) continue;
                var piece = go.AddComponent<Sp01Piece>();
                piece.pieceId = p.id;
                piece.selectedMaterial = mGold;
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();

            log.Append($"pieces={pieces.Length} root=Stage/SP01Root/SP01Static");
            return log.ToString();
        }

        static GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            var r = go.GetComponent<MeshRenderer>();
            if (r != null && mat != null) r.sharedMaterial = mat;
            return go;
        }
    }
}
