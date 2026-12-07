using System.Collections.Generic;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    public sealed partial class WorldOrbPreview
    {
        private static readonly Color32[] Palette =
        {
            new Color32(234, 232, 225, 255), // 0 Stone
            new Color32(46, 50, 56, 255),    // 1 Asphalt
            new Color32(82, 90, 99, 255),    // 2 Slate
            new Color32(138, 99, 69, 255),   // 3 Wood
            new Color32(201, 169, 97, 255),  // 4 Gold
            new Color32(92, 126, 102, 255),  // 5 Sage
            new Color32(106, 141, 168, 255), // 6 MistBlue
            new Color32(223, 213, 197, 255)  // 7 Cream
        };

        private static readonly Dictionary<string, Mesh> MeshCache = new Dictionary<string, Mesh>();
        private static Texture2D _paletteTex;
        private static Material _sharedMat;

        public static Material GetSharedCoreMaterial()
        {
            if (_sharedMat != null) return _sharedMat;
            if (_paletteTex == null)
            {
                _paletteTex = new Texture2D(Palette.Length, 1, TextureFormat.RGBA32, false)
                { name = "WorldOrb_Palette", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                _paletteTex.SetPixels32(Palette);
                _paletteTex.Apply(false, true);
            }
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            _sharedMat = new Material(shader)
            { name = "MAT_WorldOrb_MicroCore", color = Color.white, enableInstancing = true };
            if (_sharedMat.HasProperty("_BaseMap")) _sharedMat.SetTexture("_BaseMap", _paletteTex);
            if (_sharedMat.HasProperty("_MainTex")) _sharedMat.SetTexture("_MainTex", _paletteTex);
            if (_sharedMat.HasProperty("_BaseColor")) _sharedMat.SetColor("_BaseColor", Color.white);
            if (_sharedMat.HasProperty("_Smoothness")) _sharedMat.SetFloat("_Smoothness", 0.25f);
            return _sharedMat;
        }

        public static Mesh BuildCoreMesh(string orbId)
        {
            string key = string.IsNullOrEmpty(orbId) ? "living" : orbId.Trim().ToLowerInvariant();
            if (MeshCache.TryGetValue(key, out var cached) && cached != null) return cached;
            var verts = new List<Vector3>(192);
            var norms = new List<Vector3>(192);
            var uvs = new List<Vector2>(192);
            var tris = new List<int>(288);
            BuildLayout(key, verts, norms, uvs, tris);
            var mesh = new Mesh { name = "WorldOrbCore_" + key };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            MeshCache[key] = mesh;
            return mesh;
        }

        private static void BuildLayout(string key, List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> t)
        {
            if (key == "street")
            {
                AddBox(v, n, uv, t, new Vector3(0f, -0.02f, 0f), new Vector3(0.86f, 0.04f, 0.86f), 1);
                AddBox(v, n, uv, t, new Vector3(-0.24f, 0.16f, 0.20f), new Vector3(0.24f, 0.34f, 0.24f), 2);
                AddBox(v, n, uv, t, new Vector3(0.24f, 0.22f, 0.18f), new Vector3(0.22f, 0.46f, 0.24f), 6);
                AddBox(v, n, uv, t, new Vector3(-0.22f, 0.12f, -0.22f), new Vector3(0.20f, 0.24f, 0.20f), 0);
                AddBox(v, n, uv, t, new Vector3(0.22f, 0.14f, -0.22f), new Vector3(0.22f, 0.28f, 0.20f), 2);
                AddBox(v, n, uv, t, new Vector3(0f, 0.14f, 0f), new Vector3(0.04f, 0.28f, 0.04f), 4);
                return;
            }
            if (key == "convenience_store")
            {
                AddBox(v, n, uv, t, new Vector3(0f, -0.02f, 0f), new Vector3(0.88f, 0.04f, 0.88f), 1);
                AddBox(v, n, uv, t, new Vector3(0.06f, 0.17f, 0.16f), new Vector3(0.54f, 0.34f, 0.36f), 0);
                AddBox(v, n, uv, t, new Vector3(0.06f, 0.25f, -0.05f), new Vector3(0.56f, 0.06f, 0.12f), 4);
                AddBox(v, n, uv, t, new Vector3(-0.18f, 0.10f, -0.20f), new Vector3(0.18f, 0.18f, 0.12f), 6);
                AddBox(v, n, uv, t, new Vector3(0.18f, 0.08f, -0.22f), new Vector3(0.14f, 0.14f, 0.10f), 5);
                return;
            }
            if (key == "outdoor_open")
            {
                AddBox(v, n, uv, t, new Vector3(0f, -0.02f, 0f), new Vector3(0.92f, 0.04f, 0.92f), 5);
                AddBox(v, n, uv, t, new Vector3(-0.22f, 0.12f, 0.22f), new Vector3(0.24f, 0.24f, 0.16f), 2);
                AddBox(v, n, uv, t, new Vector3(0.24f, 0.16f, 0.24f), new Vector3(0.18f, 0.32f, 0.18f), 0);
                AddBox(v, n, uv, t, new Vector3(0f, 0.07f, -0.10f), new Vector3(0.10f, 0.14f, 0.10f), 4);
                return;
            }
            if (key == "studio_blank")
            {
                AddBox(v, n, uv, t, new Vector3(0f, -0.02f, 0f), new Vector3(0.84f, 0.04f, 0.84f), 0);
                AddBox(v, n, uv, t, new Vector3(0f, 0.18f, 0.30f), new Vector3(0.68f, 0.36f, 0.05f), 2);
                AddBox(v, n, uv, t, new Vector3(0f, 0.08f, -0.04f), new Vector3(0.14f, 0.16f, 0.14f), 4);
                return;
            }
            AddBox(v, n, uv, t, new Vector3(0f, -0.02f, 0f), new Vector3(0.84f, 0.04f, 0.84f), 3);
            AddBox(v, n, uv, t, new Vector3(0f, 0.16f, 0.38f), new Vector3(0.84f, 0.32f, 0.05f), 0);
            AddBox(v, n, uv, t, new Vector3(-0.38f, 0.16f, 0f), new Vector3(0.05f, 0.32f, 0.84f), 0);
            AddBox(v, n, uv, t, new Vector3(0f, 0.08f, 0.22f), new Vector3(0.36f, 0.12f, 0.14f), 7);
            AddBox(v, n, uv, t, new Vector3(0f, 0.05f, -0.06f), new Vector3(0.22f, 0.06f, 0.14f), 4);
        }

        private static void AddBox(List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> t,
            Vector3 c, Vector3 s, int colorIdx)
        {
            Vector3 h = s * 0.5f;
            Vector2 u = new Vector2((colorIdx + 0.5f) / Palette.Length, 0.5f);
            AddFace(v, n, uv, t, c, new Vector3(-h.x, -h.y, h.z), new Vector3(h.x, -h.y, h.z),
                new Vector3(h.x, h.y, h.z), new Vector3(-h.x, h.y, h.z), Vector3.forward, u);
            AddFace(v, n, uv, t, c, new Vector3(h.x, -h.y, -h.z), new Vector3(-h.x, -h.y, -h.z),
                new Vector3(-h.x, h.y, -h.z), new Vector3(h.x, h.y, -h.z), Vector3.back, u);
            AddFace(v, n, uv, t, c, new Vector3(h.x, -h.y, h.z), new Vector3(h.x, -h.y, -h.z),
                new Vector3(h.x, h.y, -h.z), new Vector3(h.x, h.y, h.z), Vector3.right, u);
            AddFace(v, n, uv, t, c, new Vector3(-h.x, -h.y, -h.z), new Vector3(-h.x, -h.y, h.z),
                new Vector3(-h.x, h.y, h.z), new Vector3(-h.x, h.y, -h.z), Vector3.left, u);
            AddFace(v, n, uv, t, c, new Vector3(-h.x, h.y, h.z), new Vector3(h.x, h.y, h.z),
                new Vector3(h.x, h.y, -h.z), new Vector3(-h.x, h.y, -h.z), Vector3.up, u);
            AddFace(v, n, uv, t, c, new Vector3(-h.x, -h.y, -h.z), new Vector3(h.x, -h.y, -h.z),
                new Vector3(h.x, -h.y, h.z), new Vector3(-h.x, -h.y, h.z), Vector3.down, u);
        }

        private static void AddFace(List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> t,
            Vector3 c, Vector3 a, Vector3 b, Vector3 d, Vector3 e, Vector3 norm, Vector2 u)
        {
            int idx = v.Count;
            v.Add(c + a); v.Add(c + b); v.Add(c + d); v.Add(c + e);
            n.Add(norm); n.Add(norm); n.Add(norm); n.Add(norm);
            uv.Add(u); uv.Add(u); uv.Add(u); uv.Add(u);
            t.Add(idx); t.Add(idx + 1); t.Add(idx + 2);
            t.Add(idx); t.Add(idx + 2); t.Add(idx + 3);
        }
    }
}
