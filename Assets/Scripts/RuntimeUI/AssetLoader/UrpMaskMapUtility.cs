using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// glTF metallic-roughness 到 URP Lit MaskMap 的通道转换。
    /// 输入：B=metallic，G=roughness；输出：R=metallic，G=occlusion，B=detail，A=smoothness。
    /// 仅在有真实 metallic-roughness 纹理时调用，不生成空 MaskMap 凑门禁。
    /// </summary>
    public static class UrpMaskMapUtility
    {
        public static Texture2D BuildMaskMap(Texture2D metallicRoughness, string name = "TEX_URP_MaskMap")
        {
            if (metallicRoughness == null) return null;
            var src = metallicRoughness.GetPixels32();
            var dst = new Color32[src.Length];
            for (int i = 0; i < src.Length; i++)
            {
                dst[i] = new Color32(src[i].b, 255, 0, (byte)(255 - src[i].g));
            }
            var mask = new Texture2D(metallicRoughness.width, metallicRoughness.height,
                TextureFormat.RGBA32, true, true) { name = name };
            mask.SetPixels32(dst);
            mask.wrapMode = metallicRoughness.wrapMode;
            mask.filterMode = FilterMode.Bilinear;
            mask.Apply(true, false);
            return mask;
        }

        public static Texture2D ApplyToMaterial(Material material, Texture2D metallicRoughness)
        {
            if (material == null || !material.HasProperty("_MaskMap")) return null;
            var mask = BuildMaskMap(metallicRoughness, material.name + "_MaskMap");
            if (mask == null) return null;
            material.SetTexture("_MaskMap", mask);
            material.EnableKeyword("_MASKMAP");
            return mask;
        }
    }
}
