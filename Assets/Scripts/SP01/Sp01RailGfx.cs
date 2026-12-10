// 工具条的极简 UI 图元：一片 Quad 网格 + 一份 URP Unlit 材质 + TMP 3D 文字。
// 抽出来单独成文件，一是让 Sp01ToolRail 守住 200 行红线，二是这些图元可被其他世界空间工具复用。

using TMPro;
using UnityEngine;

namespace ShotField.SP01
{
    internal static class Sp01RailGfx
    {
        static Mesh s_Quad;
        static Mesh s_Tri;
        static Shader s_Shader;

        public static Transform Quad(string name, Transform parent, Vector2 size, Color color, float z)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = QuadMesh();
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = MakeMaterial(color);
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            go.transform.localScale = new Vector3(size.x, size.y, 1f);
            go.transform.localPosition = new Vector3(0f, 0f, z);
            return go.transform;
        }

        public static Transform Quad(string name, Transform parent, Vector2 size, Texture tex, float z)
        {
            var t = Quad(name, parent, size, Color.white, z);
            var m = t.GetComponent<MeshRenderer>().sharedMaterial;
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
            return t;
        }

        public static void Label(Transform parent, string text, float w, float h, float fontSize = 9.5f)
        {
            var go = new GameObject("Label", typeof(RectTransform), typeof(TextMeshPro));
            go.transform.SetParent(parent, false);
            var tmp = go.GetComponent<TextMeshPro>();
            tmp.font = Resources.Load<TMP_FontAsset>("Fonts/ShotFieldSansSC SDF");
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.color = new Color(0.949f, 0.937f, 0.914f, 1f);
            tmp.alignment = TextAlignmentOptions.Center;
            // 字号直接按 rect 单位给（调用方按面板高度的比例传），
            // 不用 autoSizing：它在世界空间 TMP 上会把字压到看不清。
            tmp.enableAutoSizing = false;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.raycastTarget = false;
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(w * 100f, h * 100f);
            // 父级 Quad 的 localScale 就是它的世界尺寸，这里必须把它除掉，
            // 否则字跟着缩到几毫米——之前审片条不可读就是这么来的。
            var p = parent.localScale;
            go.transform.localScale = new Vector3(
                0.01f / Mathf.Max(1e-4f, p.x), 0.01f / Mathf.Max(1e-4f, p.y), 1f);
            go.transform.localPosition = new Vector3(0f, 0f, -0.006f);
        }

        public static Transform Triangle(string name, Transform parent, float w, float h, Color color, float z)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = TriMesh();
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = MakeMaterial(color);
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            go.transform.localScale = new Vector3(w, h, 1f);
            go.transform.localPosition = new Vector3(0f, 0f, z);
            return go.transform;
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
            s_Quad.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            s_Quad.RecalculateNormals();
            return s_Quad;
        }

        static Material MakeMaterial(Color color)
        {
            // 只缓存 Shader，不缓存 Material：Material 是引擎对象，域重载后引用会失效变成品红。
            if (s_Shader == null)
            {
                s_Shader = Shader.Find("Universal Render Pipeline/Unlit");
                if (s_Shader == null) s_Shader = Shader.Find("Unlit/Color");
            }
            var m = new Material(s_Shader) { name = "M_Sp01Rail" };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            if (m.HasProperty("_Color")) m.SetColor("_Color", color);
            m.renderQueue = 3000;
            return m;
        }
    }
}
