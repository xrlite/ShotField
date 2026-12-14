using UnityEditor;
using UnityEngine;

public static class Sp01PreviewAssets
{
    public static void Build()
    {
        var colors = new[] { "276F77", "F9E6BC", "E26E36", "173C43", "80B9AE" };
        foreach (var hex in colors)
        {
            // 设备端必须放在「嵌套的 Resources」里：SpatialAdapter 导出器对顶层 Assets/Resources 用绝对路径、
            // 整目录不导出（2026-12-14 实测：UI 预制体与材质在设备上全部缺失）。
            string path = "Assets/SP01/Resources/UI/ModelBlock" + hex;
            if (AssetDatabase.LoadAssetAtPath<GameObject>(path + ".prefab")) continue;
            var material = AssetDatabase.LoadAssetAtPath<Material>(path + ".mat");
            if (!material)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                ColorUtility.TryParseHtmlString("#" + hex, out var color);
                material.color = color;
                AssetDatabase.CreateAsset(material,path + ".mat");
            }
            var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            part.name = "ModelBlock" + hex;
            part.GetComponent<Collider>().enabled = false;
            part.GetComponent<Renderer>().sharedMaterial = material;
            PrefabUtility.SaveAsPrefabAsset(part,path + ".prefab",out bool saved);
            Object.DestroyImmediate(part);
            if (!saved) throw new System.InvalidOperationException(path);
        }
        AssetDatabase.SaveAssets();
        SpatialMvpBuild.BuildMvp();
    }
}
