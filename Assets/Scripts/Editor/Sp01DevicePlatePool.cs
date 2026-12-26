using System.IO;
using UnityEditor;
using UnityEngine;

namespace ShotField.EditorTools
{
    /// <summary>
    /// 设备端 UI 专用「冷银石墨 + 语义色」预导出底板池。
    /// 材质用 URP/Unlit：SpatialAdapter 后端仍同步 BaseColor，但不参与设备端动态灯光，
    /// 首页/弹窗底板因此不会像 URP/Lit 那样被场景曝光冲成惨白白板。
    /// </summary>
    public static class Sp01DevicePlatePool
    {
        const string Dir = "Assets/SP01/Resources/UI";
        const string PrefabListPath = "Assets/SP01/Resources/Sp01DevicePrefabs.asset";
        static readonly string[] Hex = { "1C1C1E", "2C2C2E", "3A3A3C", "F5F5F7", "0A84FF", "FF3B30" };

        [MenuItem("ShotField/UI/Rebuild Device UI Plate Pool")]
        public static void Rebuild()
        {
            Directory.CreateDirectory(Dir);
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
            {
                Debug.LogError("[UIPLATE] Universal Render Pipeline/Unlit shader not found");
                if (Application.isBatchMode) EditorApplication.Exit(1);
                return;
            }

            var list = AssetDatabase.LoadAssetAtPath<ScriptableObject>(PrefabListPath);
            if (list == null)
            {
                Debug.LogError("[UIPLATE] missing " + PrefabListPath);
                if (Application.isBatchMode) EditorApplication.Exit(1);
                return;
            }
            // Sp01DevicePrefabs 在 Assembly-CSharp（无 asmdef），Editor asmdef 不能直接引用 → 用 SerializedObject 写列表。
            var so = new SerializedObject(list);
            var arr = so.FindProperty("prefabs");
            if (arr == null || !arr.isArray)
            {
                Debug.LogError("[UIPLATE] prefabs property missing on " + PrefabListPath);
                if (Application.isBatchMode) EditorApplication.Exit(1);
                return;
            }

            for (int i = 0; i < Hex.Length; i++)
            {
                string hex = Hex[i];
                string basePath = Dir + "/UIPlate" + hex;
                ColorUtility.TryParseHtmlString("#" + hex, out var color);

                var mat = AssetDatabase.LoadAssetAtPath<Material>(basePath + ".mat");
                if (mat == null)
                {
                    mat = new Material(shader) { name = "UIPlate" + hex };
                    AssetDatabase.CreateAsset(mat, basePath + ".mat");
                }
                else if (mat.shader != shader)
                {
                    mat.shader = shader;
                }
                // 设备端 SDK 会把 BaseColor 做一次 gamma 编码后再送给后端（等价于把资产里的颜色当线性值）；
                // 材质按 glTF 规范存线性值，后端最终显示的才是设计口径里的 sRGB 色（#1C1C1E / #0A84FF 等）。
                var linear = color.linear;
                mat.SetColor("_BaseColor", linear);
                mat.SetColor("_Color", linear);
                EditorUtility.SetDirty(mat);

                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(basePath + ".prefab");
                if (prefab == null)
                {
                    var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    cube.name = "UIPlate" + hex;
                    var col = cube.GetComponent<Collider>();
                    if (col != null) col.enabled = false;
                    cube.GetComponent<MeshRenderer>().sharedMaterial = mat;
                    PrefabUtility.SaveAsPrefabAsset(cube, basePath + ".prefab");
                    Object.DestroyImmediate(cube);
                    prefab = AssetDatabase.LoadAssetAtPath<GameObject>(basePath + ".prefab");
                }
                else
                {
                    using (var scope = new PrefabUtility.EditPrefabContentsScope(basePath + ".prefab"))
                    {
                        var root = scope.prefabContentsRoot;
                        var col = root.GetComponent<Collider>();
                        if (col != null) col.enabled = false;
                        var mr = root.GetComponent<MeshRenderer>();
                        if (mr == null) mr = root.AddComponent<MeshRenderer>();
                        mr.sharedMaterial = mat;
                    }
                    prefab = AssetDatabase.LoadAssetAtPath<GameObject>(basePath + ".prefab");
                }

                if (prefab == null) continue;
                bool exists = false;
                for (int k = 0; k < arr.arraySize; k++)
                    if (arr.GetArrayElementAtIndex(k).objectReferenceValue == prefab) { exists = true; break; }
                if (!exists)
                {
                    arr.InsertArrayElementAtIndex(arr.arraySize);
                    arr.GetArrayElementAtIndex(arr.arraySize - 1).objectReferenceValue = prefab;
                }
            }

            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(list);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[UIPLATE] built=" + Hex.Length + " listed=" + arr.arraySize);
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }
    }
}
