using System.Collections.Generic;
using UnityEngine;
using ShotField.RuntimeUI;

namespace ShotField.SP01
{
    internal static partial class Sp01RailGfx
    {
        static GameObject s_BlockPrefab;
        static Material s_BlockBase;
        static readonly Dictionary<Color32, Material> s_BlockMats = new Dictionary<Color32, Material>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetBlockCache()
        {
            s_BlockPrefab = null;
            s_BlockBase = null;
            s_BlockMats.Clear();
        }

        // Device SpatialAdapter only syncs pre-exported prefabs and URP/Lit/Unlit materials;
        // runtime QuadMesh + custom SpatialGlass shaders produce INVALID_OBJECT and vanish.
        internal static Transform SpawnBlock(string name, Transform parent, Vector2 size, Color color, float z, float depth = 0.004f)
        {
            if (s_BlockPrefab == null) s_BlockPrefab = Resources.Load<GameObject>("UI/ModelBlockF9E6BC") ?? Resources.Load<GameObject>("UI/ModelBlock173C43");
            if (s_BlockPrefab == null) return null;
            var go = Object.Instantiate(s_BlockPrefab, parent, false);
            go.name = name;
            go.layer = 2;
            var col = go.GetComponent<Collider>();
            if (col != null) Object.Destroy(col);
            var mr = go.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                if (s_BlockBase == null) s_BlockBase = mr.sharedMaterial;
                mr.sharedMaterial = BlockMaterial(color);
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
            go.transform.localScale = new Vector3(Mathf.Max(0.002f, size.x), Mathf.Max(0.002f, size.y), depth);
            go.transform.localPosition = new Vector3(0f, 0f, z);
            return go.transform;
        }

        internal static Material BlockMaterial(Color c)
        {
            var key = new Color32((byte)Mathf.RoundToInt(Mathf.Clamp01(c.r) * 255f),
                                  (byte)Mathf.RoundToInt(Mathf.Clamp01(c.g) * 255f),
                                  (byte)Mathf.RoundToInt(Mathf.Clamp01(c.b) * 255f), 255);
            if (s_BlockMats.TryGetValue(key, out var cached) && cached != null) return cached;
            if (s_BlockBase == null)
            {
                var p = Resources.Load<GameObject>("UI/ModelBlockF9E6BC") ?? Resources.Load<GameObject>("UI/ModelBlock173C43");
                var pmr = p != null ? p.GetComponent<MeshRenderer>() : null;
                if (pmr != null) s_BlockBase = pmr.sharedMaterial;
            }
            var mat = s_BlockBase != null ? new Material(s_BlockBase) : MakeMaterial(c);
            mat.name = $"M_Sp01Block_{key.r:X2}{key.g:X2}{key.b:X2}";
            var solid = new Color(c.r, c.g, c.b, 1f);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", solid);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", solid);
            // 设备端后端只认导出过的材质资产：运行时实例不登记就是一块棋盘格占位。
            Sp01DeviceMaterial.Register(mat, s_BlockBase);
            s_BlockMats[key] = mat;
            return mat;
        }

        static Material GlassMaterial(Vector2 size, Color color, float radiusMm, int queue)
        {
            // 只缓存源材质，不缓存实例：实例是引擎对象，域重载后引用会失效变成品红。
            if (s_Glass == null) s_Glass = Resources.Load<Material>("UI/SpatialGlass");
            if (s_Glass == null) return MakeMaterial(color);   // 缺材质时退回纯色面，不留粉红
            var m = new Material(s_Glass) { name = "M_Sp01Glass" };
            // 令牌 α 是按普通背景定的；世界空间面板后面可能是高亮 HDR 场景（沙盘灯箱、便利店灯带），
            // 0.92 会透出明显残影。网格面板统一抬到 0.96，仍留一点通透感但不再干扰阅读。
            m.SetColor("_BaseColor", new Color(color.r, color.g, color.b, Mathf.Max(color.a, 0.96f)));
            m.SetFloat("_CornerRadius", radiusMm);
            m.SetFloat("_BorderWidth", 1f);
            m.SetColor("_BorderColor", SpatialUiKit.GlassBorderColor);
            m.SetColor("_HighlightColor", SpatialUiKit.GlassHighlightColor);
            m.SetFloat("_HighlightHeight", 10f);
            m.SetFloat("_InnerGlow", SpatialUiKit.IsDark ? 0.14f : 0.18f);
            m.SetVector("_RectSize", new Vector4(size.x * 1000f, size.y * 1000f, 0f, 0f));
            m.renderQueue = queue;
            return m;
        }

        static Material MakeMaterial(Color color)
        {
            if (s_Shader == null)
            {
                s_Shader = Shader.Find("Universal Render Pipeline/Unlit");
                if (s_Shader == null) s_Shader = Shader.Find("Unlit/Color");
            }
            var m = new Material(s_Shader) { name = "M_Sp01Rail" };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            if (m.HasProperty("_Color")) m.SetColor("_Color", color);
            m.renderQueue = 2900;
            return m;
        }

        static Mesh TriMesh()
        {
            if (s_Tri != null) return s_Tri;
            s_Tri = new Mesh { name = "Sp01RailTri" };
            s_Tri.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, 0f, 0f), new Vector3(-0.5f, 0.5f, 0f)
            };
            s_Tri.uv = new[] { new Vector2(0, 0), new Vector2(1, 0.5f), new Vector2(0, 1) };
            s_Tri.triangles = new[] { 0, 2, 1 };
            s_Tri.RecalculateNormals();
            return s_Tri;
        }

        static Mesh QuadMesh()
        {
            if (s_Quad != null) return s_Quad;
            s_Quad = new Mesh { name = "Sp01RailQuad" };
            s_Quad.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f),
                new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f)
            };
            s_Quad.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
            // 玻璃 shader 会乘顶点色；没有顶点色的网格会拿到默认色，显式给白最稳。
            s_Quad.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            s_Quad.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            s_Quad.RecalculateNormals();
            return s_Quad;
        }
    }
}
