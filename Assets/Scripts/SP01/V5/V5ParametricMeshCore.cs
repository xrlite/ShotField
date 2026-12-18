// V5 轻量化参数建模确定性内核：基础体块（Box/Cylinder/Arch/Wall）+ 倒角 + 挤出 + 线性阵列 + 镜像，
// 输出有效三角网格（位置/法线/UV），并内置 Grid / Ground / Surface 三级空间磁吸坐标计算。
// PICO SpatialAdapter 6.3 口径：只产出标准 Unity Mesh 与标准材质槽，不使用材质属性块 /
// 全局 Shader 属性 / 自定义材质参数；纯数据构建，不在 Awake() 创建 GameObject。

using System;
using System.Collections.Generic;
using ShotField.SP01.Harness;
using UnityEngine;

namespace ShotField.SP01.V5
{
    public static class V5MeshPrimitives
    {
        public const string Box = "Box";
        public const string Cylinder = "Cylinder";
        public const string Arch = "Arch";
        public const string Wall = "Wall";
        public const string Cabin = "outdoor.cabin";
        public const string Boardwalk = "outdoor.boardwalk";
        public const string Parasol = "outdoor.parasol";
        public const string Lamp = "outdoor.lamp";
        public const string Shrub = "outdoor.shrub";
        public const string Palm = "outdoor.palm";
        public const string Bench = "outdoor.bench";
        public static readonly string[] All = { Box, Cylinder, Arch, Wall, Cabin, Boardwalk, Parasol, Lamp, Shrub, Palm, Bench };

        public static string Normalize(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return Box;
            string s = raw.Trim();
            foreach (string name in All)
                if (string.Equals(name, s, StringComparison.OrdinalIgnoreCase)) return name;
            string lower = s.ToLowerInvariant();
            if (lower == "cylinder" || s.Contains("柱") || s.Contains("圆柱")) return Cylinder;
            if (lower == "arch" || s.Contains("拱")) return Arch;
            if (lower == "wall" || s.Contains("墙")) return Wall;
            return Box;
        }
    }

    [Serializable]
    public sealed class V5ParametricSpec
    {
        public string primitive = V5MeshPrimitives.Box;
        public float sizeX = 1f;
        public float sizeY = 1f;
        public float sizeZ = 1f;
        public float radius = 0.5f;
        public int segments = 16;
        public float bevel = 0f;              // 边缘倒角宽度（米）
        public float extrude = 0f;            // 挤出长度（米），沿体块正向轴
        public float extrudeScale = 0.7f;     // 挤出端面相对缩放
        public int arrayCount = 1;            // 线性阵列数量（1 = 不阵列）
        public float arraySpacing = 0.5f;     // 阵列间距（米）
        public string arrayAxis = "X";        // X / Y / Z
        public bool mirror = false;           // 是否镜像复制
        public string mirrorAxis = "X";       // X / Y / Z
        public float mirrorOffset = 0f;       // 镜像平面位置（米）
    }

    public sealed class V5ParametricMeshData
    {
        public string meshId = "";
        public List<Vector3> vertices = new List<Vector3>();
        public List<Vector3> normals = new List<Vector3>();
        public List<Vector2> uvs = new List<Vector2>();
        public List<int> triangles = new List<int>();

        // A repeatable pattern of palette indices per triangle. Array and mirror preserve triangle order.
        internal List<int> palette;
        public Mesh ToMesh(string name = null)
        {
            var mesh = new Mesh { name = string.IsNullOrEmpty(name) ? "V5ParametricMesh" : name };
            if (vertices.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            if (uvs.Count == vertices.Count) mesh.SetUVs(0, uvs);
            if (palette == null || palette.Count == 0) mesh.SetTriangles(triangles, 0);
            else
            {
                mesh.subMeshCount = 3;
                var groups = new[] { new List<int>(), new List<int>(), new List<int>() };
                for (int i = 0; i < triangles.Count; i++)
                    groups[palette[i / 3 % palette.Count]].Add(triangles[i]);
                for (int i = 0; i < groups.Length; i++) mesh.SetTriangles(groups[i], i, false);
            }
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    [Serializable]
    public sealed class V5ParametricMeshResult
    {
        public string meshId = "";
        public string primitive = "";
        public string specJson = "";
        public int vertexCount;
        public int triangleCount;
        public int normalCount;
        public int uvCount;
        public bool finite;
        public Vector3 boundsCenter;
        public Vector3 boundsSize;
        [NonSerialized] public V5ParametricMeshData data;

        public Mesh ToMesh() => data != null ? data.ToMesh(meshId) : null;
    }

    [Serializable]
    public sealed class V5SnapSettings
    {
        public float groundY = 0f;
        public float gridSize = 0.25f;
        public Vector3 gridOrigin = Vector3.zero;
        public float surfaceOffset = 0f;
    }

    public enum V5SnapLevel { Ground, Grid, Surface }

    /// <summary>三级空间磁吸：Ground 贴地 / Grid 网格对齐 / Surface 任意空间表面法线吸附。</summary>
    public static class V5SnapCore
    {
        public static Vector3 SnapToGround(Vector3 point, float groundY = 0f)
        {
            point.y = groundY;
            return point;
        }

        public static Vector3 SnapToGrid(Vector3 point, float gridSize, Vector3 origin)
        {
            float g = Mathf.Max(0.001f, gridSize);
            point.x = origin.x + Mathf.Round((point.x - origin.x) / g) * g;
            point.z = origin.z + Mathf.Round((point.z - origin.z) / g) * g;
            return point;
        }

        public static Vector3 SnapToSurface(Vector3 point, Vector3 surfacePoint, Vector3 surfaceNormal, float offset = 0f)
        {
            if (surfaceNormal.sqrMagnitude < 1e-10f) return point;
            Vector3 n = surfaceNormal.normalized;
            Vector3 projected = point - n * Vector3.Dot(point - surfacePoint, n);
            return projected + n * offset;
        }

        public static Vector3 Resolve(V5SnapLevel level, Vector3 point, V5SnapSettings settings,
            Vector3 surfacePoint = default(Vector3), Vector3 surfaceNormal = default(Vector3))
        {
            var s = settings ?? new V5SnapSettings();
            switch (level)
            {
                case V5SnapLevel.Ground:
                    return SnapToGround(point, s.groundY);
                case V5SnapLevel.Grid:
                    var g = SnapToGrid(point, s.gridSize, s.gridOrigin);
                    g.y = s.groundY;
                    return g;
                case V5SnapLevel.Surface:
                    return SnapToSurface(point, surfacePoint, surfaceNormal, s.surfaceOffset);
                default:
                    return point;
            }
        }
    }

    public static class V5ParametricMeshCore
    {
        public static V5ParametricMeshResult Build(V5ParametricSpec raw)
        {
            var spec = Sanitize(raw);
            var mb = new V5MeshBuilder();
            string prim = V5MeshPrimitives.Normalize(spec.primitive);
            List<int> palette = null;
            if (V5OutdoorKit.Contains(prim)) palette = V5OutdoorKit.Build(mb, spec);
            else if (prim == V5MeshPrimitives.Cylinder) BuildCylinder(mb, spec);
            else BuildPrism(mb, prim, spec);

            if (spec.arrayCount > 1)
                mb.ApplyArray(AxisVector(spec.arrayAxis) * spec.arraySpacing, spec.arrayCount);
            if (spec.mirror)
                mb.ApplyMirror(AxisIndex(spec.mirrorAxis), spec.mirrorOffset);

            var data = new V5ParametricMeshData
            {
                vertices = mb.vertices,
                normals = mb.normals,
                uvs = mb.uvs,
                palette = palette,
                triangles = mb.triangles
            };
            string specJson = JsonUtility.ToJson(spec);
            data.meshId = "mesh." + HarnessValidator.Sha256Hex(specJson).Substring(0, 10);
            Vector3 min, max;
            mb.ComputeBounds(out min, out max);
            return new V5ParametricMeshResult
            {
                meshId = data.meshId,
                primitive = prim,
                specJson = specJson,
                vertexCount = data.vertices.Count,
                triangleCount = data.triangles.Count / 3,
                normalCount = data.normals.Count,
                uvCount = data.uvs.Count,
                finite = IsFinite(data),
                boundsCenter = (min + max) * 0.5f,
                boundsSize = max - min,
                data = data
            };
        }

        public static Mesh BuildMesh(V5ParametricSpec spec)
        {
            var result = Build(spec);
            return result != null ? result.ToMesh() : null;
        }

        static V5ParametricSpec Sanitize(V5ParametricSpec raw)
        {
            var s = new V5ParametricSpec();
            if (raw == null) return s;
            s.primitive = V5MeshPrimitives.Normalize(raw.primitive);
            s.sizeX = Safe(raw.sizeX, 1f, 0.02f, 100f);
            s.sizeY = Safe(raw.sizeY, 1f, 0.02f, 100f);
            s.sizeZ = Safe(raw.sizeZ, 1f, 0.02f, 100f);
            s.radius = Safe(raw.radius, 0.5f, 0.02f, 50f);
            s.segments = Mathf.Clamp(raw.segments <= 0 ? 16 : raw.segments, 3, 64);
            s.bevel = Safe(raw.bevel, 0f, 0f, 50f);
            s.extrude = Safe(raw.extrude, 0f, 0f, 50f);
            s.extrudeScale = Safe(raw.extrudeScale, 0.7f, 0.05f, 4f);
            s.arrayCount = Mathf.Clamp(raw.arrayCount <= 0 ? 1 : raw.arrayCount, 1, 32);
            s.arraySpacing = Safe(raw.arraySpacing, 0.5f, 0f, 50f);
            s.arrayAxis = NormalizeAxis(raw.arrayAxis);
            s.mirror = raw.mirror;
            s.mirrorAxis = NormalizeAxis(raw.mirrorAxis);
            s.mirrorOffset = Safe(raw.mirrorOffset, 0f, -100f, 100f);
            return s;
        }

        static float Safe(float v, float fallback, float min, float max)
        {
            if (float.IsNaN(v) || float.IsInfinity(v)) return fallback;
            return Mathf.Clamp(v, min, max);
        }

        static string NormalizeAxis(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "X";
            string s = raw.Trim().ToUpperInvariant();
            return s == "Y" || s == "Z" ? s : "X";
        }

        static int AxisIndex(string axis)
        {
            string s = NormalizeAxis(axis);
            return s == "Y" ? 1 : (s == "Z" ? 2 : 0);
        }

        static Vector3 AxisVector(string axis)
        {
            int i = AxisIndex(axis);
            return i == 0 ? Vector3.right : (i == 1 ? Vector3.up : Vector3.forward);
        }

        static bool IsFinite(V5ParametricMeshData d)
        {
            if (d.vertices.Count == 0 || d.triangles.Count == 0 || d.normals.Count != d.vertices.Count) return false;
            for (int i = 0; i < d.vertices.Count; i++)
            {
                var p = d.vertices[i];
                var n = d.normals[i];
                if (float.IsNaN(p.x) || float.IsNaN(p.y) || float.IsNaN(p.z)
                    || float.IsInfinity(p.x) || float.IsInfinity(p.y) || float.IsInfinity(p.z)) return false;
                if (float.IsNaN(n.x) || float.IsNaN(n.y) || float.IsNaN(n.z)
                    || float.IsInfinity(n.x) || float.IsInfinity(n.y) || float.IsInfinity(n.z)) return false;
            }
            for (int i = 0; i < d.triangles.Count; i++)
                if (d.triangles[i] < 0 || d.triangles[i] >= d.vertices.Count) return false;
            return true;
        }

        // ── 棱柱类体块：Box / Wall / Arch（XY 剖面沿 Z 居中挤出）──

        internal static void BuildPrism(V5MeshBuilder mb, string prim, V5ParametricSpec spec)
        {
            float depth = spec.sizeZ;
            List<Vector2> outer, inset;
            float b;
            if (prim == V5MeshPrimitives.Arch)
                BuildArchLoops(spec.sizeX, spec.sizeY, depth, spec.bevel, spec.segments, out outer, out inset, out b);
            else
                BuildRectLoops(spec.sizeX, spec.sizeY, depth, spec.bevel, out outer, out inset, out b);
            AddPrism(mb, outer, b > 0f ? inset : outer, depth, b, spec.extrude, spec.extrudeScale);
        }

        static void BuildRectLoops(float w, float h, float depth, float bevel,
            out List<Vector2> outer, out List<Vector2> inset, out float b)
        {
            float hx = w * 0.5f;
            b = Mathf.Min(bevel, Mathf.Min(hx * 0.9f, Mathf.Min(h * 0.45f, depth * 0.45f)));
            if (b < 0.0001f) b = 0f;
            outer = new List<Vector2>
            {
                new Vector2(-hx, 0f), new Vector2(hx, 0f), new Vector2(hx, h), new Vector2(-hx, h)
            };
            float ix = Mathf.Max(0.001f, hx - b);
            float y0 = b, y1 = Mathf.Max(b + 0.001f, h - b);
            inset = new List<Vector2>
            {
                new Vector2(-ix, y0), new Vector2(ix, y0), new Vector2(ix, y1), new Vector2(-ix, y1)
            };
        }

        static void BuildArchLoops(float w, float h, float depth, float bevel, int arcSegments,
            out List<Vector2> outer, out List<Vector2> inset, out float b)
        {
            float rx = w * 0.5f;
            float ry = Mathf.Min(rx, h);
            float springY = Mathf.Max(0f, h - ry);
            b = bevel;
            if (springY <= 0.02f) b = 0f;
            b = Mathf.Min(b, Mathf.Min(rx * 0.85f, Mathf.Min(ry * 0.85f, Mathf.Min(depth * 0.45f, h * 0.45f))));
            if (b >= springY - 0.005f) b = 0f;
            if (b < 0.0001f) b = 0f;
            int segs = Mathf.Clamp(arcSegments, 4, 64);
            outer = BuildArchLoop(rx, ry, springY, 0f, segs);
            float irx = Mathf.Max(0.005f, rx - b);
            float iry = Mathf.Max(0.005f, ry - b);
            inset = BuildArchLoop(irx, iry, springY, b, segs);
        }

        static List<Vector2> BuildArchLoop(float rx, float ry, float springY, float bottomY, int segs)
        {
            var loop = new List<Vector2> { new Vector2(-rx, bottomY) };
            if (springY > bottomY + 1e-4f) loop.Add(new Vector2(rx, bottomY));
            for (int k = 0; k <= segs; k++)
            {
                float t = Mathf.PI * k / segs;
                var p = new Vector2(rx * Mathf.Cos(t), springY + ry * Mathf.Sin(t));
                if ((p - loop[loop.Count - 1]).sqrMagnitude < 1e-10f) continue;
                loop.Add(p);
            }
            if (loop.Count > 1 && (loop[loop.Count - 1] - loop[0]).sqrMagnitude < 1e-10f) loop.RemoveAt(loop.Count - 1);
            return loop;
        }

        static void AddPrism(V5MeshBuilder mb, List<Vector2> outer, List<Vector2> capLoop, float depth,
            float bevel, float extrude, float extrudeScale)
        {
            int n = outer.Count;
            if (n < 3) return;
            float half = depth * 0.5f;
            float b = Mathf.Min(bevel, half * 0.9f);
            float z0 = -half + b, z1 = half - b;
            var cum = new float[n + 1];
            for (int i = 0; i < n; i++)
                cum[i + 1] = cum[i] + Vector2.Distance(outer[i], outer[(i + 1) % n]);
            float total = Mathf.Max(1e-5f, cum[n]);

            for (int i = 0; i < n; i++)
            {
                Vector2 p0 = outer[i], p1 = outer[(i + 1) % n];
                Vector3 out2 = EdgeOutward(p0, p1);
                if (out2.sqrMagnitude < 1e-12f) continue;
                float u0 = cum[i] / total, u1 = cum[i + 1] / total;
                mb.AddQuadFlat(new Vector3(p0.x, p0.y, z0), new Vector3(p1.x, p1.y, z0),
                    new Vector3(p1.x, p1.y, z1), new Vector3(p0.x, p0.y, z1), out2,
                    new Vector2(u0, 0f), new Vector2(u1, 0f), new Vector2(u1, 1f), new Vector2(u0, 1f));
                if (b > 0f)
                {
                    Vector2 q0 = capLoop[i], q1 = capLoop[(i + 1) % n];
                    mb.AddQuadFlat(new Vector3(p0.x, p0.y, z0), new Vector3(p1.x, p1.y, z0),
                        new Vector3(q1.x, q1.y, -half), new Vector3(q0.x, q0.y, -half),
                        out2 + Vector3.back,
                        new Vector2(u0, 0f), new Vector2(u1, 0f), new Vector2(u1, 1f), new Vector2(u0, 1f));
                    mb.AddQuadFlat(new Vector3(p0.x, p0.y, z1), new Vector3(p1.x, p1.y, z1),
                        new Vector3(q1.x, q1.y, half), new Vector3(q0.x, q0.y, half),
                        out2 + Vector3.forward,
                        new Vector2(u0, 0f), new Vector2(u1, 0f), new Vector2(u1, 1f), new Vector2(u0, 1f));
                }
            }

            AddCap(mb, capLoop, -half, false);
            AddCap(mb, capLoop, half, true);

            if (extrude > 0.0001f)
            {
                Vector2 center = Centroid(capLoop);
                float scale = Mathf.Max(0.05f, extrudeScale);
                var endLoop = new List<Vector2>(n);
                for (int i = 0; i < n; i++) endLoop.Add(center + (capLoop[i] - center) * scale);
                float zEnd = half + extrude;
                for (int i = 0; i < n; i++)
                {
                    Vector2 p0 = capLoop[i], p1 = capLoop[(i + 1) % n];
                    Vector2 e0 = endLoop[i], e1 = endLoop[(i + 1) % n];
                    Vector3 out2 = EdgeOutward(p0, p1);
                    mb.AddQuadFlat(new Vector3(p0.x, p0.y, half), new Vector3(p1.x, p1.y, half),
                        new Vector3(e1.x, e1.y, zEnd), new Vector3(e0.x, e0.y, zEnd), out2,
                        new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f));
                }
                AddCap(mb, endLoop, zEnd, true);
            }
        }

        static void AddCap(V5MeshBuilder mb, List<Vector2> loop, float z, bool front)
        {
            int n = loop.Count;
            if (n < 3) return;
            float minX = loop[0].x, maxX = loop[0].x, minY = loop[0].y, maxY = loop[0].y;
            for (int i = 1; i < n; i++)
            {
                minX = Mathf.Min(minX, loop[i].x); maxX = Mathf.Max(maxX, loop[i].x);
                minY = Mathf.Min(minY, loop[i].y); maxY = Mathf.Max(maxY, loop[i].y);
            }
            Vector2 c = Centroid(loop);
            Vector3 outward = front ? Vector3.forward : Vector3.back;
            Vector3 c3 = new Vector3(c.x, c.y, z);
            Vector2 uvC = MapUv(c, minX, maxX, minY, maxY);
            for (int i = 0; i < n; i++)
            {
                Vector2 p0 = loop[i], p1 = loop[(i + 1) % n];
                mb.AddTriangleFlat(c3, new Vector3(p0.x, p0.y, z), new Vector3(p1.x, p1.y, z), outward,
                    uvC, MapUv(p0, minX, maxX, minY, maxY), MapUv(p1, minX, maxX, minY, maxY));
            }
        }

        static Vector2 MapUv(Vector2 p, float minX, float maxX, float minY, float maxY)
        {
            float w = Mathf.Max(1e-4f, maxX - minX), h = Mathf.Max(1e-4f, maxY - minY);
            return new Vector2((p.x - minX) / w, (p.y - minY) / h);
        }

        static Vector3 EdgeOutward(Vector2 p0, Vector2 p1)
        {
            Vector2 d = p1 - p0;
            Vector3 v = new Vector3(d.y, -d.x, 0f);
            return v.sqrMagnitude < 1e-14f ? Vector3.zero : v.normalized;
        }

        static Vector2 Centroid(List<Vector2> loop)
        {
            Vector2 sum = Vector2.zero;
            for (int i = 0; i < loop.Count; i++) sum += loop[i];
            return loop.Count > 0 ? sum / loop.Count : Vector2.zero;
        }

        // ── 圆柱体块（沿 +Y 站立，底面 y=0）──

        static void BuildCylinder(V5MeshBuilder mb, V5ParametricSpec spec)
        {
            float r = spec.radius;
            float h = spec.sizeY;
            int n = Mathf.Clamp(spec.segments, 6, 64);
            float b = Mathf.Min(spec.bevel, Mathf.Min(r * 0.8f, h * 0.45f));
            if (b < 0.0001f) b = 0f;

            if (b > 0f)
            {
                AddConeSide(mb, r, r, b, h - b, n, 0f, 1f);
                AddCylinderChamfer(mb, r, b, r - b, 0f, n, false);
                AddCylinderCap(mb, r - b, 0f, n, false);
                AddCylinderChamfer(mb, r, h - b, r - b, h, n, true);
                AddCylinderCap(mb, r - b, h, n, true);
            }
            else
            {
                AddConeSide(mb, r, r, 0f, h, n, 0f, 1f);
                AddCylinderCap(mb, r, 0f, n, false);
                AddCylinderCap(mb, r, h, n, true);
            }

            if (spec.extrude > 0.0001f)
            {
                float rTop = b > 0f ? r - b : r;
                float rEnd = Mathf.Max(0.005f, rTop * Mathf.Max(0.05f, spec.extrudeScale));
                AddConeSide(mb, rTop, rEnd, h, h + spec.extrude, n, 0f, 1f);
                AddCylinderCap(mb, rEnd, h + spec.extrude, n, true);
            }
        }

        static void AddConeSide(V5MeshBuilder mb, float r0, float r1, float y0, float y1, int n, float v0, float v1)
        {
            for (int i = 0; i < n; i++)
            {
                float a0 = Mathf.PI * 2f * i / n;
                float a1 = Mathf.PI * 2f * (i + 1) / n;
                Vector3 n0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0));
                Vector3 n1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1));
                Vector3 p00 = new Vector3(r0 * Mathf.Cos(a0), y0, r0 * Mathf.Sin(a0));
                Vector3 p01 = new Vector3(r0 * Mathf.Cos(a1), y0, r0 * Mathf.Sin(a1));
                Vector3 p10 = new Vector3(r1 * Mathf.Cos(a0), y1, r1 * Mathf.Sin(a0));
                Vector3 p11 = new Vector3(r1 * Mathf.Cos(a1), y1, r1 * Mathf.Sin(a1));
                float u0 = (float)i / n, u1 = (float)(i + 1) / n;
                mb.AddQuadSmooth(p00, p01, p11, p10, n0, n1, n1, n0, n0 + n1,
                    new Vector2(u0, v0), new Vector2(u1, v0), new Vector2(u1, v1), new Vector2(u0, v1));
            }
        }

        static void AddCylinderChamfer(V5MeshBuilder mb, float rOuter, float yOuter, float rInner, float yInner,
            int n, bool top)
        {
            float sign = top ? 1f : -1f;
            for (int i = 0; i < n; i++)
            {
                float a0 = Mathf.PI * 2f * i / n;
                float a1 = Mathf.PI * 2f * (i + 1) / n;
                Vector3 radial0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0));
                Vector3 radial1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1));
                Vector3 o0 = new Vector3(rOuter * radial0.x, yOuter, rOuter * radial0.z);
                Vector3 o1 = new Vector3(rOuter * radial1.x, yOuter, rOuter * radial1.z);
                Vector3 i0 = new Vector3(rInner * radial0.x, yInner, rInner * radial0.z);
                Vector3 i1 = new Vector3(rInner * radial1.x, yInner, rInner * radial1.z);
                Vector3 outward = radial0 + radial1 + new Vector3(0f, sign, 0f);
                float u0 = (float)i / n, u1 = (float)(i + 1) / n;
                mb.AddQuadFlat(o0, o1, i1, i0, outward,
                    new Vector2(u0, 0f), new Vector2(u1, 0f), new Vector2(u1, 1f), new Vector2(u0, 1f));
            }
        }

        static void AddCylinderCap(V5MeshBuilder mb, float radius, float y, int n, bool top)
        {
            Vector3 outward = top ? Vector3.up : Vector3.down;
            Vector3 center = new Vector3(0f, y, 0f);
            float inv = 1f / (2f * Mathf.Max(0.001f, radius));
            Vector2 uvC = new Vector2(0.5f, 0.5f);
            for (int i = 0; i < n; i++)
            {
                float a0 = Mathf.PI * 2f * i / n;
                float a1 = Mathf.PI * 2f * (i + 1) / n;
                Vector3 p0 = new Vector3(radius * Mathf.Cos(a0), y, radius * Mathf.Sin(a0));
                Vector3 p1 = new Vector3(radius * Mathf.Cos(a1), y, radius * Mathf.Sin(a1));
                mb.AddTriangleFlat(center, p0, p1, outward, uvC,
                    new Vector2(0.5f + p0.x * inv, 0.5f + p0.z * inv),
                    new Vector2(0.5f + p1.x * inv, 0.5f + p1.z * inv));
            }
        }
    }

    /// <summary>确定性网格累加器：复制边、重算法线朝向、支持阵列/镜像变换。</summary>
    internal sealed class V5MeshBuilder
    {
        public readonly List<Vector3> vertices = new List<Vector3>();
        public readonly List<Vector3> normals = new List<Vector3>();
        public readonly List<Vector2> uvs = new List<Vector2>();
        public readonly List<int> triangles = new List<int>();

        public void AddQuadFlat(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward,
            Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (n.sqrMagnitude < 1e-14f) n = Vector3.Cross(c - a, d - a);
            if (n.sqrMagnitude < 1e-14f) return;
            n.Normalize();
            if (Vector3.Dot(n, outward) < 0f)
            {
                var tb = b; b = d; d = tb;
                var tu = ub; ub = ud; ud = tu;
                n = -n;
            }
            AddQuad(a, b, c, d, n, n, n, n, ua, ub, uc, ud);
        }

        public void AddQuadSmooth(Vector3 a, Vector3 b, Vector3 c, Vector3 d,
            Vector3 na, Vector3 nb, Vector3 nc, Vector3 nd, Vector3 outward,
            Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
        {
            Vector3 gn = Vector3.Cross(b - a, c - a);
            if (gn.sqrMagnitude < 1e-14f) gn = Vector3.Cross(c - a, d - a);
            if (gn.sqrMagnitude < 1e-14f) return;
            if (Vector3.Dot(gn, outward) < 0f)
            {
                var tb = b; b = d; d = tb;
                var tn = nb; nb = nd; nd = tn;
                var tu = ub; ub = ud; ud = tu;
            }
            AddQuad(a, b, c, d, na, nb, nc, nd, ua, ub, uc, ud);
        }

        public void AddTriangleFlat(Vector3 a, Vector3 b, Vector3 c, Vector3 outward, Vector2 ua, Vector2 ub, Vector2 uc)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (n.sqrMagnitude < 1e-14f) return;
            n.Normalize();
            if (Vector3.Dot(n, outward) < 0f)
            {
                var tb = b; b = c; c = tb;
                var tu = ub; ub = uc; uc = tu;
                n = -n;
            }
            int i0 = vertices.Count;
            vertices.Add(a); vertices.Add(b); vertices.Add(c);
            normals.Add(n); normals.Add(n); normals.Add(n);
            uvs.Add(ua); uvs.Add(ub); uvs.Add(uc);
            triangles.Add(i0); triangles.Add(i0 + 1); triangles.Add(i0 + 2);
        }

        void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d,
            Vector3 na, Vector3 nb, Vector3 nc, Vector3 nd,
            Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
        {
            int i0 = vertices.Count;
            vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
            normals.Add(SafeNormal(na)); normals.Add(SafeNormal(nb)); normals.Add(SafeNormal(nc)); normals.Add(SafeNormal(nd));
            uvs.Add(ua); uvs.Add(ub); uvs.Add(uc); uvs.Add(ud);
            triangles.Add(i0); triangles.Add(i0 + 1); triangles.Add(i0 + 2);
            triangles.Add(i0); triangles.Add(i0 + 2); triangles.Add(i0 + 3);
        }

        static Vector3 SafeNormal(Vector3 n)
        {
            float m = n.magnitude;
            return m > 1e-8f ? n / m : Vector3.up;
        }

        public void ApplyArray(Vector3 offset, int count)
        {
            if (count <= 1 || offset.sqrMagnitude < 1e-12f) return;
            int vCount = vertices.Count;
            int iCount = triangles.Count;
            for (int k = 1; k < count; k++)
            {
                Vector3 off = offset * k;
                int baseIndex = vertices.Count;
                for (int i = 0; i < vCount; i++)
                {
                    vertices.Add(vertices[i] + off);
                    normals.Add(normals[i]);
                    if (i < uvs.Count) uvs.Add(uvs[i]);
                }
                for (int i = 0; i < iCount; i++) triangles.Add(triangles[i] + baseIndex);
            }
        }

        public void ApplyMirror(int axis, float planeOffset)
        {
            int vCount = vertices.Count;
            int iCount = triangles.Count;
            int baseIndex = vertices.Count;
            for (int i = 0; i < vCount; i++)
            {
                Vector3 p = vertices[i];
                Vector3 n = normals[i];
                if (axis == 0) { p.x = 2f * planeOffset - p.x; n.x = -n.x; }
                else if (axis == 1) { p.y = 2f * planeOffset - p.y; n.y = -n.y; }
                else { p.z = 2f * planeOffset - p.z; n.z = -n.z; }
                vertices.Add(p);
                normals.Add(n);
                if (i < uvs.Count) uvs.Add(uvs[i]);
            }
            for (int i = 0; i < iCount; i += 3)
            {
                triangles.Add(triangles[i] + baseIndex);
                triangles.Add(triangles[i + 2] + baseIndex);
                triangles.Add(triangles[i + 1] + baseIndex);
            }
        }

        public void ComputeBounds(out Vector3 min, out Vector3 max)
        {
            if (vertices.Count == 0) { min = max = Vector3.zero; return; }
            min = max = vertices[0];
            for (int i = 1; i < vertices.Count; i++)
            {
                min = Vector3.Min(min, vertices[i]);
                max = Vector3.Max(max, vertices[i]);
            }
        }
    }
}
