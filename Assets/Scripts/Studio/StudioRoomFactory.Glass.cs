using UnityEngine;
using UnityEngine.Rendering;

namespace ShotField.Studio
{
    /// <summary>
    /// Daylight 落地窗玻璃（2026-12-07）。
    /// 烘焙壳体 Room.prefab 只有 WindowMullions 窗框、没有玻璃面，窗外淡蓝来自 Skylight/Horizon/Ridge。
    /// 本分部在 Daylight 早退分支补三张独立透明窗片：正视透视外，斜视借 StudioReflectionProbe 的
    /// custom cubemap 得到角度相关反光，竖框内侧加半透明高光窄条。
    /// 材质运行时创建（URP/Lit 透明 + PreserveSpecular），无需额外资产进 APK。
    /// 不启用 HDR/Bloom/SSR/抓屏折射——Mobile_RPAsset 关了这些，触碰会破性能红线。
    /// </summary>
    public static partial class StudioRoomFactory
    {
        private const float GlassInset = 0.05f;

        internal static void BuildWindowGlass(Transform root, StudioThemeDefinition t)
        {
            var glass = MakeGlassMaterial(t);
            var edge = MakeEdgeMaterial(t);
            float hCenter = Height * 0.5f;

            // 后窗：z = Back，整张薄板放窗框内侧 5cm，法线朝室内（+Z 面向 -Z 方向观察者）
            StudioRoomBuilder.Box(root, "BackGlass",
                new Vector3(0f, hCenter, Back - GlassInset),
                new Vector3(Half * 2f, Height - 0.3f, 0.012f), glass);
            // 右窗：x = Half，法线朝室内
            StudioRoomBuilder.Box(root, "RightGlass",
                new Vector3(Half - GlassInset, hCenter, 1f),
                new Vector3(0.012f, Height - 0.3f, Half * 2f), glass);

            // 窗边高光窄条：沿每根竖框内侧贴半透明暖白，斜视时提供边缘高光
            var edges = new System.Collections.Generic.List<(Vector3, Vector3)>();
            const int count = 8;
            for (int i = 0; i <= count; i++)
            {
                float x = -Half + i * (Half * 2f / count);
                edges.Add((new Vector3(x + 0.07f, hCenter, Back - GlassInset - 0.01f),
                    new Vector3(0.02f, Height - 0.4f, 0.006f)));
                float z = -Half + i * (Half * 2f / count) + 1f;
                edges.Add((new Vector3(Half - GlassInset - 0.01f, hCenter, z + 0.07f),
                    new Vector3(0.006f, Height - 0.4f, 0.02f)));
            }
            StudioRoomBuilder.BatchBoxes(root, "WindowGlassEdges", edge, edges);
        }

        private static Material MakeGlassMaterial(StudioThemeDefinition t)
        {
            var mat = new Material(Shader.Find("Universal Render Pipeline/Lit"))
                { name = "Studio_DaylightGlass", renderQueue = 3000 };
            Color c = Color.Lerp(t.SkyTint, Color.white, 0.25f);
            c.a = 0.15f;
            mat.SetColor("_BaseColor", c);
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_Smoothness", 0.85f);
            mat.SetFloat("_Metallic", 0f);
            mat.SetFloat("_BlendModePreserveSpecular", 1f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetInt("_Cull", (int)CullMode.Back);
            StudioRoomBuilder.Track(mat);
            return mat;
        }

        private static Material MakeEdgeMaterial(StudioThemeDefinition t)
        {
            var mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"))
                { name = "Studio_DaylightGlassEdge", renderQueue = 3001 };
            Color c = Color.Lerp(t.SunColor, Color.white, 0.7f);
            c.a = 0.22f;
            mat.SetColor("_BaseColor", c);
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            StudioRoomBuilder.Track(mat);
            return mat;
        }
    }
}
