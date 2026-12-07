#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShotField.EditorTools
{
    /// <summary>
    /// 超标资产轻量化（S2 + M1）：多部件遍历 + 体素聚类 LOD 烘焙。
    /// 支持既有家具与 SGS_20261206 五件套（LOD0~6k / LOD1~2.5k / LOD2~800，无 MeshCollider）。
    /// </summary>
    public static partial class AssetLodBaker
    {
        private static readonly string[] Targets =
        {
            "Assets/Models/Furniture/potted_plant_02/Imported/potted_plant_02.prefab",
            "Assets/Models/Furniture/modern_wooden_cabinet/Imported/modern_wooden_cabinet.prefab",
        };
        private static readonly string[] SgsTargets =
        {
            "Assets/Models/Furniture/SGS_20261206/Prefabs/daylight_table.prefab",
            "Assets/Models/Furniture/SGS_20261206/Prefabs/forge_table.prefab",
            "Assets/Models/Furniture/SGS_20261206/Prefabs/command_table.prefab",
            "Assets/Models/Furniture/SGS_20261206/Prefabs/lounge_chair.prefab",
            "Assets/Models/Furniture/SGS_20261206/Prefabs/sculpture_vase.prefab",
        };
        private static readonly int[] SgsTriTargets = { 6000, 2500, 800 };
        private static readonly float[] LodHeights = { 0.45f, 0.16f, 0.04f };
        private const float Lod1Ratio = 0.34f;
        private const float Lod2Ratio = 0.12f;
        private const int MinStageTris = 120;
        private static int _stageTotal;
        private static int _stagePass;

        public static void Run()
        {
            int ok = 0;
            _stageTotal = _stagePass = 0;
            for (int i = 0; i < Targets.Length; i++)
                if (Bake(Targets[i], null)) ok++;
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            bool pass = ok == Targets.Length && _stagePass == _stageTotal && _stageTotal > 0;
            Debug.Log("LOD-BAKE-RESULT=" + (pass ? "PASS" : "FAIL") + " (prefabs " + ok + "/"
                + Targets.Length + ", stages " + _stagePass + "/" + _stageTotal + ")");
            if (Application.isBatchMode) EditorApplication.Exit(pass ? 0 : 1);
        }

        public static bool BakeSgsPrefabs()
        {
            EnableSgsInstancing();
            int ok = 0;
            _stageTotal = _stagePass = 0;
            for (int i = 0; i < SgsTargets.Length; i++)
                if (Bake(SgsTargets[i], SgsTriTargets)) ok++;
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            bool pass = ok == SgsTargets.Length && _stagePass == _stageTotal && _stageTotal > 0;
            Debug.Log($"[LOD-BAKE-SGS] PASS={pass} prefabs={ok}/{SgsTargets.Length} stages={_stagePass}/{_stageTotal}");
            return pass;
        }

        private static void EnableSgsInstancing()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets/Models/Furniture/SGS_20261206/Materials" }))
            {
                var mat = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                if (mat == null || mat.enableInstancing) continue;
                mat.enableInstancing = true;
                EditorUtility.SetDirty(mat);
            }
        }

        private static bool Bake(string prefabPath, int[] triTargets)
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (root == null) { Debug.LogError("[LOD-BAKE-SKIP] prefab 不存在: " + prefabPath); return false; }
            TuneImporter(prefabPath);
            return BuildLodPrefab(root, prefabPath, triTargets);
        }

        private static void TuneImporter(string prefabPath)
        {
            string folder = Path.GetDirectoryName(prefabPath).Replace('\\', '/');
            foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { folder }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var imp = AssetImporter.GetAtPath(path) as ModelImporter;
                if (imp == null) continue;
                if (imp.optimizeMeshVertices && imp.optimizeMeshPolygons
                    && imp.meshCompression == ModelImporterMeshCompression.Medium) continue;
                imp.optimizeMeshVertices = true;
                imp.optimizeMeshPolygons = true;
                imp.meshCompression = ModelImporterMeshCompression.Medium;
                imp.SaveAndReimport();
            }
        }

        private static bool BuildLodPrefab(GameObject srcRoot, string prefabPath, int[] triTargets)
        {
            var srcFilters = srcRoot.GetComponentsInChildren<MeshFilter>(true);
            if (srcFilters.Length == 0) return false;
            string dir = Path.GetDirectoryName(prefabPath).Replace('\\', '/');
            string name = Path.GetFileNameWithoutExtension(prefabPath);
            string lodDir = dir + "/LOD";
            if (!AssetDatabase.IsValidFolder(lodDir)) AssetDatabase.CreateFolder(dir, "LOD");

            var root = new GameObject(name + "_LOD");
            var group = root.AddComponent<LODGroup>();
            var lods = new LOD[3];
            bool allOk = true;

            for (int i = 0; i < 3; i++)
            {
                var stage = Object.Instantiate(srcRoot, root.transform);
                stage.name = "LOD" + i;
                stage.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                stage.transform.localScale = Vector3.one;
                foreach (var col in stage.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(col);

                var stageFilters = stage.GetComponentsInChildren<MeshFilter>(true);
                var stageRenderers = stage.GetComponentsInChildren<Renderer>(true);
                for (int r = 0; r < stageRenderers.Length; r++)
                {
                    stageRenderers[r].shadowCastingMode = ShadowCastingMode.Off;
                    stageRenderers[r].receiveShadows = false;
                }

                bool bakeThisStage = triTargets != null || i > 0;
                if (bakeThisStage)
                {
                    _stageTotal++;
                    bool stagePass = true;
                    var bakedMeshes = new List<Mesh>();
                    for (int p = 0; p < srcFilters.Length; p++)
                    {
                        var srcMesh = srcFilters[p].sharedMesh;
                        if (srcMesh == null) { stagePass = false; continue; }
                        int srcTris = CountTris(srcMesh);
                        int target = triTargets != null
                            ? Mathf.Max(MinStageTris, Mathf.Min(srcTris - 1, triTargets[i]))
                            : Mathf.Max(MinStageTris, Mathf.RoundToInt(srcTris * (i == 1 ? Lod1Ratio : Lod2Ratio)));
                        float ratio = Mathf.Clamp((float)target / Mathf.Max(1, srcTris), 0.01f, 0.92f);
                        var clustered = srcTris <= target ? null : Cluster(srcMesh, ratio, target, srcTris);
                        int got = clustered == null ? srcTris : CountTris(clustered);
                        bool ok = clustered == null ? srcTris <= target * 2.5f : (got >= target * 0.40f && got <= target * 2.5f && got < srcTris);
                        if (!ok) stagePass = false;
                        Debug.Log($"[LOD-BAKE-PART] {name} LOD{i} Part{p}: src={srcTris} target={target} got={got} -> {(ok ? "OK" : "FAIL")}");
                        var finalMesh = clustered != null ? clustered : srcMesh;
                        finalMesh.name = $"{srcMesh.name}_LOD{i}";
                        stageFilters[p].sharedMesh = finalMesh;
                        if (clustered != null) bakedMeshes.Add(clustered);
                    }
                    if (stagePass) _stagePass++; else allOk = false;
                    SaveLodAsset(lodDir + "/" + name + "_LOD" + i + ".asset", bakedMeshes);
                }
                lods[i] = new LOD(LodHeights[i], stageRenderers);
            }

            group.SetLODs(lods);
            group.RecalculateBounds();
            PrefabUtility.SaveAsPrefabAsset(root, lodDir + "/" + name + "_LOD.prefab");
            Object.DestroyImmediate(root);
            return allOk;
        }

        private static void SaveLodAsset(string assetPath, List<Mesh> meshes)
        {
            if (meshes == null || meshes.Count == 0) return;
            if (File.Exists(assetPath)) AssetDatabase.DeleteAsset(assetPath);
            AssetDatabase.CreateAsset(meshes[0], assetPath);
            for (int p = 1; p < meshes.Count; p++) AssetDatabase.AddObjectToAsset(meshes[p], assetPath);
        }
    }
}
#endif
