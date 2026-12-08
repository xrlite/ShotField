using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// SP01 的"光照烘进 base map"工具：逐像素算好明暗与色温写进 PNG，再包成 URP/Unlit 材质。
/// 运行时不需要任何 Light / Light Probe / ambient / Skybox。
/// </summary>
public static class SpatialMvpBake
{
    public const string ArtDir = "Assets/Art/SpatialMVP";
    const int Res = 256;

    public static Color Shade(float u, float v, float light, bool bright = false)
    {
        float topLight = Mathf.Lerp(bright ? 0.62f : 0.42f, 1f, v);
        float edge = Mathf.Lerp(0.78f, 1f, Mathf.SmoothStep(0f, 1f, 1f - Mathf.Abs(u - 0.5f) * 2f));
        float k = light * topLight * edge;
        var tint = bright ? new Color(0.94f, 0.90f, 0.84f) : new Color(0.86f, 0.82f, 0.76f);
        var c = new Color(tint.r * k, tint.g * k, tint.b * k, 1f);
        if (!bright && (u < 0.012f || u > 0.988f || v < 0.012f || v > 0.988f))
            c += new Color(0.34f, 0.27f, 0.17f) * light;
        return c;
    }

    public static Color Backdrop(float u, float v)
    {
        var c = Color.Lerp(new Color(0.050f, 0.044f, 0.038f), new Color(0.115f, 0.096f, 0.080f), v);
        float d = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.40f));
        float glow = Mathf.Clamp01(1f - d / 0.46f);
        c += new Color(0.30f, 0.22f, 0.14f) * (glow * glow * 0.42f);
        float vig = Mathf.Clamp01(1.22f - Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.48f)) * 1.15f);
        return new Color(c.r * vig, c.g * vig, c.b * vig, 1f);
    }

    public static Color FloorBake(float u, float v)
    {
        float d = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.52f));
        float pool = Mathf.Clamp01(1f - d / 0.40f);
        var c = new Color(0.038f, 0.033f, 0.029f) + new Color(0.42f, 0.33f, 0.22f) * (pool * pool * 0.55f);
        return c + new Color(0.55f, 0.42f, 0.24f) * (Mathf.Exp(-Mathf.Pow((d - 0.34f) * 22f, 2f)) * 0.10f);
    }

    public static Texture2D Tex(string name, System.Func<float, float, Color> f)
    {
        string png = ArtDir + "/" + name + ".png";
        var t = new Texture2D(Res, Res, TextureFormat.RGBA32, false);
        var px = new Color[Res * Res];
        for (int y = 0; y < Res; y++)
            for (int x = 0; x < Res; x++)
                px[y * Res + x] = f((x + 0.5f) / Res, (y + 0.5f) / Res);
        t.SetPixels(px);
        t.Apply();
        File.WriteAllBytes(png, t.EncodeToPNG());
        Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(png, ImportAssetOptions.ForceUpdate);
        if (AssetImporter.GetAtPath(png) is TextureImporter imp)
        {
            imp.sRGBTexture = true;
            imp.mipmapEnabled = false;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(png);
    }

    public static Material Mat(string name, Texture2D tex)
    {
        string path = ArtDir + "/" + name + ".mat";
        var sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Texture");
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(sh);
            AssetDatabase.CreateAsset(m, path);
        }
        else if (sh != null && m.shader != sh) m.shader = sh;
        m.SetTexture("_BaseMap", tex);
        m.SetTexture("_MainTex", tex);
        m.SetColor("_BaseColor", Color.white);
        m.SetColor("_Color", Color.white);
        EditorUtility.SetDirty(m);
        return m;
    }
}
