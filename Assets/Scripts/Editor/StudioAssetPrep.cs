#if UNITY_EDITOR
using System.Collections.Generic;
using ShotField.Studio;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ShotField.EditorTools
{
    /// <summary>
    /// M1 工作室资产与场景清理工具：
    /// 1) 烘焙 SGS_20261206 五件套 LOD0/1/2（无 MeshCollider）；
    /// 2) 清理 HallArt.prefab 与 SC01_Main.unity 中粗糙旧大厅与暗柱底座引用（不删磁盘文件），
    ///    保留 [WarmHall]、WarmHallVisualController、SceneOrbDirector、SceneOrb_* 与 TabletopAnchor；
    /// 3) 在 SC01_Main.unity 序列化绑定 [StudioEnvironment] 的 5 个 LOD 预制体引用以打包进 APK。
    /// </summary>
    public static class StudioAssetPrep
    {
        private const string ScenePath = "Assets/Scenes/SC01_Main.unity";
        private const string HallPrefabPath = "Assets/Prefabs/Stages/HallArt.prefab";
        private const string LodDir = "Assets/Models/Furniture/SGS_20261206/Prefabs/LOD/";

        private static readonly string[] HallClutter =
        {
            "ArchOuter", "ArchMiddle", "ArchInner", "PortalGlow", "KeyEmitter", "KeyBeam",
            "PortalSpill", "WashLeft", "WashRight", "FloorPool", "ChairLeft", "ChairRight",
            "WallFront", "WallBack", "WallLeft", "WallRight", "Platform", "PlatformGoldRing", "TablePedestal"
        };

        private static readonly string[] SceneClutter =
        {
            "STUDIO_Lighting_v05", "STUDIO_OpenEdge", "STUDIO_Boundary", "STUDIO_Truss", "STUDIO_Lights"
        };

        private static readonly string[] WarmHallClutter =
        {
            "HallEnvironment/GradientDome", "HallEnvironment/Dais_Base", "HallEnvironment/Dais_Top",
            "HallEnvironment/Dais_GoldLine", "HallEnvironment/Arch_Outer", "HallEnvironment/Arch_Middle",
            "HallEnvironment/Arch_Inner", "CeilingFixture", "LightShaft",
            "DirectorTable/Table_Foot", "DirectorTable/Table_Pedestal",
            "DirectorTable/Table_GoldCollar", "DirectorTable/Table_IvorySlab", "DirectorTable/Table_GoldFrame"
        };

        [MenuItem("ShotField/Studio/Prepare Studio Assets & Clean Scene")]
        public static void Run()
        {
            bool lodOk = AssetLodBaker.BakeSgsPrefabs();
            CleanHallPrefab();
            CleanMainScene();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[StudioAssetPrep] PREP-RESULT={(lodOk ? "PASS" : "FAIL")}");
            if (Application.isBatchMode) EditorApplication.Exit(lodOk ? 0 : 1);
        }

        private static void CleanHallPrefab()
        {
            var root = PrefabUtility.LoadPrefabContents(HallPrefabPath);
            if (root == null) return;
            try
            {
                foreach (var name in HallClutter)
                {
                    var tr = FindDeepChild(root.transform, name);
                    if (tr != null) Object.DestroyImmediate(tr.gameObject);
                }
                var dt = root.transform.Find("DirectorTable");
                var daylightTable = AssetDatabase.LoadAssetAtPath<GameObject>(LodDir + "daylight_table_LOD.prefab");
                if (dt != null && daylightTable != null && dt.Find("DaylightWorkbench_LOD") == null)
                {
                    var inst = (GameObject)PrefabUtility.InstantiatePrefab(daylightTable, dt);
                    inst.name = "DaylightWorkbench_LOD";
                    inst.transform.localPosition = Vector3.zero;
                }
                PrefabUtility.SaveAsPrefabAsset(root, HallPrefabPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        private static void CleanMainScene()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            foreach (var name in SceneClutter)
            {
                var go = GameObject.Find(name);
                if (go != null) go.SetActive(false);
            }

            var warmHall = GameObject.Find("[WarmHall]");
            if (warmHall != null)
            {
                foreach (var rel in WarmHallClutter)
                {
                    var tr = warmHall.transform.Find(rel);
                    if (tr != null) tr.gameObject.SetActive(false);
                }
                var inset = warmHall.transform.Find("DirectorTable/Table_Inset");
                if (inset != null && inset.TryGetComponent<Renderer>(out var r)) r.enabled = false;
            }

            BindStudioEnvironment();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        private static void BindStudioEnvironment()
        {
            var env = Object.FindAnyObjectByType<StudioEnvironment>(FindObjectsInactive.Include);
            if (env == null)
            {
                var go = new GameObject("[StudioEnvironment]");
                env = go.AddComponent<StudioEnvironment>();
            }
            var so = new SerializedObject(env);
            SetObj(so, "daylightTablePrefab", LodDir + "daylight_table_LOD.prefab");
            SetObj(so, "forgeTablePrefab", LodDir + "forge_table_LOD.prefab");
            SetObj(so, "commandTablePrefab", LodDir + "command_table_LOD.prefab");
            SetObj(so, "loungeChairPrefab", LodDir + "lounge_chair_LOD.prefab");
            SetObj(so, "sculptureVasePrefab", LodDir + "sculpture_vase_LOD.prefab");
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(env);
        }

        private static void SetObj(SerializedObject so, string prop, string assetPath)
        {
            var p = so.FindProperty(prop);
            if (p != null) p.objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
        }

        private static Transform FindDeepChild(Transform parent, string targetName)
        {
            var stack = new Stack<Transform>();
            stack.Push(parent);
            while (stack.Count > 0)
            {
                var cur = stack.Pop();
                if (cur.name == targetName) return cur;
                for (int i = 0; i < cur.childCount; i++) stack.Push(cur.GetChild(i));
            }
            return null;
        }
    }
}
#endif
