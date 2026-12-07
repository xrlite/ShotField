using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShotField.Studio
{
    public static class StudioRoomBuilder
    {
        private static readonly Dictionary<string, Material> SessionMats = new Dictionary<string, Material>();
        private static List<Object> _tracked;
        private static Mesh _unitQuad;

        public static void BeginSession(List<Object> tracked) { SessionMats.Clear(); _tracked = tracked; _unitQuad = null; }
        public static void EndSession() { SessionMats.Clear(); _tracked = null; _unitQuad = null; }
        internal static void Track(Object asset) { if (asset != null && _tracked != null) _tracked.Add(asset); }

        public static Material Lit(Color color, float smoothness) => LitTextured(color, smoothness, null);
        public static Material LitTextured(Color color, float smoothness, Texture2D texture)
        {
            var mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", smoothness);
            if (texture != null) mat.SetTexture("_BaseMap", texture);
            Track(mat);
            return mat;
        }
        public static Material Unlit(Color color, bool doubleSided = false)
        {
            string key = (doubleSided ? "ds_" : "u_") + ColorUtility.ToHtmlStringRGBA(color);
            if (SessionMats.TryGetValue(key, out var cached) && cached != null) return cached;
            var mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"))
                { name = "Studio_" + key, enableInstancing = true };
            mat.SetColor("_BaseColor", color);
            if (doubleSided) mat.SetInt("_Cull", 0);
            SessionMats[key] = mat;
            Track(mat);
            return mat;
        }

        public static Material SoftDecalMat(Color color, Texture2D maskTex)
        {
            var mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"))
                { name = "Studio_SoftDecal", enableInstancing = true, renderQueue = 2990 };
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetTexture("_BaseMap", maskTex);
            mat.SetColor("_BaseColor", color);
            Track(mat);
            return mat;
        }

        public static Color Shade(Color color, float k) => new Color(color.r * k, color.g * k, color.b * k, color.a);

        public static GameObject Box(Transform parent, string name, Vector3 center, Vector3 size, Material mat,
            Quaternion? rotation = null)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = center;
            go.transform.localScale = size;
            if (rotation.HasValue) go.transform.rotation = rotation.Value;
            SetupRenderer(go.GetComponent<MeshRenderer>(), mat);
            if (Application.isPlaying) Object.Destroy(go.GetComponent<Collider>());
            else Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }

        public static GameObject BatchBoxes(Transform parent, string name, Material mat,
            IReadOnlyList<(Vector3 center, Vector3 size)> boxes)
        {
            if (boxes == null || boxes.Count == 0) return null;
            int n = boxes.Count;
            var verts = new Vector3[n * 24];
            var norms = new Vector3[n * 24];
            var tris = new int[n * 36];
            for (int b = 0; b < n; b++) AppendBox(verts, norms, tris, b, boxes[b].center, boxes[b].size);

            var mesh = new Mesh { name = name + "_Merged" };
            if (verts.Length > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            Track(mesh);

            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            SetupRenderer(go.GetComponent<MeshRenderer>(), mat);
            return go;
        }

        public static GameObject SoftQuad(Transform parent, string name, Vector3 center, Vector2 size,
            Material mat, float yawDeg = 0f)
        {
            if (_unitQuad == null)
            {
                _unitQuad = new Mesh { name = "Studio_SoftQuad" };
                _unitQuad.SetVertices(new[] { new Vector3(-0.5f, 0, -0.5f), new Vector3(0.5f, 0, -0.5f), new Vector3(0.5f, 0, 0.5f), new Vector3(-0.5f, 0, 0.5f) });
                _unitQuad.SetNormals(new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up });
                _unitQuad.SetUVs(0, new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) });
                _unitQuad.SetTriangles(new[] { 0, 2, 1, 0, 3, 2 }, 0);
                _unitQuad.RecalculateBounds();
                Track(_unitQuad);
            }
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(center, Quaternion.Euler(0f, yawDeg, 0f));
            go.transform.localScale = new Vector3(size.x, 1f, size.y);
            go.GetComponent<MeshFilter>().sharedMesh = _unitQuad;
            SetupRenderer(go.GetComponent<MeshRenderer>(), mat);
            return go;
        }

        public static Texture2D CreateSoftGradientTex(int size, float power)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
                { name = "Studio_SoftMask", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[size * size];
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f - half) / half, dy = (y + 0.5f - half) / half;
                float a = Mathf.Pow(Mathf.SmoothStep(1f, 0f, Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy))), power);
                px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
            tex.SetPixels32(px);
            tex.Apply(false, false);
            Track(tex);
            return tex;
        }

        public static GameObject Ridge(Transform parent, string name, float radius, float baseHeight,
            float amplitude, int seed, Material mat, int segments = 72)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            var verts = new Vector3[segments * 2];
            var tris = new int[segments * 6];
            for (int i = 0; i < segments; i++)
            {
                float a = i / (float)segments * Mathf.PI * 2f;
                float h = baseHeight + amplitude * (0.55f * Mathf.Sin(a * 3f + seed) + 0.30f * Mathf.Sin(a * 7f + seed * 1.7f) + 0.15f * Mathf.Sin(a * 13f + seed * 2.3f));
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                verts[i * 2] = dir * radius + Vector3.up * (-2f);
                verts[i * 2 + 1] = dir * radius + Vector3.up * h;
                int n = (i + 1) % segments;
                tris[i * 6] = i * 2; tris[i * 6 + 1] = i * 2 + 1; tris[i * 6 + 2] = n * 2;
                tris[i * 6 + 3] = i * 2 + 1; tris[i * 6 + 4] = n * 2 + 1; tris[i * 6 + 5] = n * 2;
            }
            var mesh = new Mesh { name = name };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            Track(mesh);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            SetupRenderer(go.GetComponent<MeshRenderer>(), mat);
            return go;
        }

        private static void SetupRenderer(MeshRenderer r, Material mat)
        {
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        private static readonly Vector3[] BoxNormals = { Vector3.up, Vector3.down, Vector3.forward, Vector3.back, Vector3.right, Vector3.left };
        private static readonly Vector3[,] BoxCorners =
        {
            { new(-0.5f,0.5f,-0.5f), new(-0.5f,0.5f,0.5f), new(0.5f,0.5f,0.5f), new(0.5f,0.5f,-0.5f) },
            { new(-0.5f,-0.5f,0.5f), new(-0.5f,-0.5f,-0.5f), new(0.5f,-0.5f,-0.5f), new(0.5f,-0.5f,0.5f) },
            { new(-0.5f,-0.5f,0.5f), new(0.5f,-0.5f,0.5f), new(0.5f,0.5f,0.5f), new(-0.5f,0.5f,0.5f) },
            { new(0.5f,-0.5f,-0.5f), new(-0.5f,-0.5f,-0.5f), new(-0.5f,0.5f,-0.5f), new(0.5f,0.5f,-0.5f) },
            { new(0.5f,-0.5f,0.5f), new(0.5f,-0.5f,-0.5f), new(0.5f,0.5f,-0.5f), new(0.5f,0.5f,0.5f) },
            { new(-0.5f,-0.5f,-0.5f), new(-0.5f,-0.5f,0.5f), new(-0.5f,0.5f,0.5f), new(-0.5f,0.5f,-0.5f) }
        };

        private static void AppendBox(Vector3[] verts, Vector3[] norms, int[] tris, int idx, Vector3 c, Vector3 s)
        {
            int vBase = idx * 24, tBase = idx * 36;
            for (int f = 0; f < 6; f++)
            {
                int fv = vBase + f * 4, ft = tBase + f * 6;
                for (int k = 0; k < 4; k++) { verts[fv + k] = c + Vector3.Scale(BoxCorners[f, k], s); norms[fv + k] = BoxNormals[f]; }
                tris[ft] = fv; tris[ft + 1] = fv + 1; tris[ft + 2] = fv + 2;
                tris[ft + 3] = fv; tris[ft + 4] = fv + 2; tris[ft + 5] = fv + 3;
            }
        }
    }
}
