using System.Collections.Generic;
using UnityEngine;
using P = ShotField.SP01.V5.V5MeshPrimitives;

namespace ShotField.SP01.V5
{
    // One definition drives catalog placement, thumbnail rendering and the parametric mesh tool.
    public static class V5OutdoorKit
    {
        internal static readonly (string id, string name, string category, Vector3 size, string tint)[] Parts =
        {
            (P.Cabin, "圆角木屋", "建筑", new Vector3(.30f, .275f, .27f), "#ECAC74"),
            (P.Boardwalk, "海边栈道", "建筑", new Vector3(.32f, .062f, .14f), "#D89F6A"),
            (P.Parasol, "遮阳伞", "道具", new Vector3(.245f, .23f, .245f), "#EA765C"),
            (P.Lamp, "海岸路灯", "道具", new Vector3(.058f, .26f, .058f), "#316271"),
            (P.Shrub, "圆叶灌木", "植被", new Vector3(.15f, .095f, .12f), "#93C872"),
            (P.Palm, "海岸棕榈", "植被", new Vector3(.22f, .34f, .22f), "#5AAB72"),
            (P.Bench, "沙滩长椅", "道具", new Vector3(.19f, .092f, .085f), "#E3AF78")
        };

        public static bool Contains(string id)
        {
            foreach (var part in Parts) if (part.id == id) return true;
            return false;
        }

        internal static Transform Attach(GameObject owner, string id)
        {
            foreach (var part in Parts)
            {
                if (part.id != id) continue;
                var entity = owner.GetComponent<V5ParametricEntity>() ?? owner.AddComponent<V5ParametricEntity>();
                var view = new GameObject("OutdoorVisual", typeof(MeshFilter), typeof(MeshRenderer), typeof(BoxCollider));
                view.transform.SetParent(owner.transform, false);
                entity.BindOutdoor(view.transform, part.name, new V5ParametricSpec
                {
                    primitive = id, sizeX = part.size.x, sizeY = part.size.y, sizeZ = part.size.z,
                    bevel = .004f
                }, part.tint);
                return view.transform;
            }
            return null;
        }

        public static void Land(Sp01Piece piece)
        {
            if (!piece || !piece.TryGetComponent<V5ParametricEntity>(out var entity) ||
                !entity.OutdoorView || !entity.OutdoorView.gameObject.activeInHierarchy) return;
            var shell = V5StudioShellBridge.Instance;
            entity.ApplySnap(shell ? shell.SnapMode : V5GameSettings.SnapLevel);
            Sp01WorldPlacement.ClampToTable(piece.GetComponent<Sp01WorldItem>());
        }

        internal static Material[] Materials(string id, Color primary)
        {
            Color dark = new Color32(59, 81, 83, 255), light = new Color32(255, 233, 183, 255);
            if (id == P.Shrub || id == P.Palm)
            {
                dark = new Color32(144, 92, 53, 255);
                light = new Color32(166, 203, 91, 255);
            }
            else if (id == P.Boardwalk || id == P.Bench) dark = new Color32(119, 73, 50, 255);
            else if (id == P.Lamp) light = new Color32(255, 190, 91, 255);
            return new[] { Sp01RailGfx.BlockMaterial(primary), Sp01RailGfx.BlockMaterial(dark),
                Sp01RailGfx.BlockMaterial(light) };
        }

        // Authored dimensions are relative to the unscaled bounding box, origin at the feet.
        // Transform normals with inverse scale to preserve sloped facets on non-uniform edits.
        internal static List<int> Build(V5MeshBuilder mesh, V5ParametricSpec spec)
        {
            var palette = new List<int>();
            var scale = new Vector3(spec.sizeX, spec.sizeY, spec.sizeZ + spec.extrude);
            float bevel = spec.bevel / Mathf.Max(scale.x, scale.y, scale.z);
            void Tint(int slot)
            {
                while (palette.Count < mesh.triangles.Count / 3) palette.Add(slot);
            }

            void Block(int slot, float x, float y, float z, float w, float h, float d,
                float roll = 0, float yaw = 0, float pitch = 0, bool arch = false)
            {
                int start = mesh.vertices.Count;
                V5ParametricMeshCore.BuildPrism(mesh, arch ? P.Arch : P.Box, new V5ParametricSpec
                {
                    sizeX = w, sizeY = h, sizeZ = d, bevel = Mathf.Min(bevel, .4f * Mathf.Min(w, h, d)),
                    segments = 12
                });
                var rotation = Quaternion.Euler(pitch, yaw, roll);
                var center = new Vector3(x, y, z);
                for (int i = start; i < mesh.vertices.Count; i++)
                {
                    mesh.vertices[i] = center + rotation * (mesh.vertices[i] - Vector3.up * (h * .5f));
                    mesh.normals[i] = rotation * mesh.normals[i];
                }
                Tint(slot);
            }

            // Faceted, closed canopies and clusters. Alternating panels are separate material regions.
            void Crown(Vector3 center, Vector3 radii, bool parasol)
            {
                const int sides = 12;
                for (int i = 0; i < sides; i++)
                {
                    Vector3 Point(int side, float y, float r)
                    {
                        float a = side * Mathf.PI * 2 / sides;
                        return center + Vector3.Scale(radii, new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r));
                    }
                    var a = Point(i, 0, 1);
                    var b = Point(i + 1, 0, 1);
                    var c = Point(i + 1, .62f, parasol ? .54f : .81f);
                    var d = Point(i, .62f, parasol ? .54f : .81f);
                    var bottom = Point(i, parasol ? -.16f : -.76f, 0);
                    mesh.AddQuadFlat(a, b, c, d, a - center, Vector2.zero, Vector2.right, Vector2.one, Vector2.up);
                    mesh.AddTriangleFlat(d, c, Point(i, 1, 0), Vector3.up, Vector2.zero, Vector2.right, Vector2.up);
                    mesh.AddTriangleFlat(a, b, bottom, Vector3.down, Vector2.zero, Vector2.right, Vector2.up);
                    Tint(parasol ? (i % 2) * 2 : i < 3 ? 2 : 0);
                }
            }

            switch (spec.primitive)
            {
                case P.Cabin:
                    Block(1, 0, .04f, 0, .96f, .08f, 1);
                    Block(0, 0, .506f, .03f, .82f, .86f, .77f, arch: true);
                    for (int i = -6; i <= 6; i++)
                    {
                        float a = i * 15f * Mathf.Deg2Rad;
                        Block(1, .445f * Mathf.Sin(a), .525f + .445f * Mathf.Cos(a), 0,
                            .12f, .056f, .96f, -15 * i);
                    }
                    Block(1, -.136f, .33f, -.376f, .25f, .50f, .05f, arch: true);
                    Block(2, -.067f, .28f, -.416f, .037f, .037f, .036f);
                    Block(2, .189f, .415f, -.373f, .26f, .24f, .055f);
                    Block(1, .189f, .415f, -.406f, .018f, .24f, .016f);
                    Block(1, .189f, .415f, -.406f, .26f, .018f, .016f);
                    Block(0, .245f, .868f, .20f, .105f, .26f, .12f);
                    break;
                case P.Boardwalk:
                    for (int i = 0; i < 10; i++)
                        Block(i % 3 == 0 ? 2 : 0, -.45f + i * .1f, .65f, 0, .094f, .19f, .93f);
                    foreach (int side in new[] { -1, 1 })
                    {
                        Block(1, 0, .47f, side * .36f, 1, .20f, .11f);
                        for (int k = -1; k <= 1; k++)
                            Block(1, k * .39f, .5f, side * .415f, .044f, 1, .14f);
                    }
                    break;
                case P.Parasol:
                    Block(1, 0, .034f, 0, .33f, .068f, .33f);
                    Block(2, 0, .486f, 0, .038f, .924f, .038f);
                    Crown(new Vector3(0, .759f, 0), new Vector3(.50f, .241f, .50f), true);
                    break;
                case P.Lamp:
                    Block(0, 0, .04f, 0, .72f, .08f, .72f);
                    Block(1, 0, .416f, 0, .20f, .70f, .20f);
                    Block(0, 0, .761f, 0, .82f, .034f, .82f);
                    Block(2, 0, .852f, 0, .65f, .15f, .65f);
                    Block(0, 0, .949f, 0, 1, .046f, 1);
                    Block(1, 0, .982f, 0, .31f, .036f, .31f);
                    break;
                case P.Shrub:
                    Block(1, 0, .159f, 0, .29f, .318f, .28f);
                    Crown(new Vector3(0, .56f, .105f), new Vector3(.38f, .44f, .38f), false);
                    Crown(new Vector3(.232f, .363f, -.12f), new Vector3(.268f, .343f, .36f), false);
                    Crown(new Vector3(-.25f, .32f, -.16f), new Vector3(.25f, .28f, .34f), false);
                    break;
                case P.Palm:
                    for (int i = 0; i < 8; i++)
                        Block(1, -.105f + i * .014f, .061f + .105f * i, 0, .136f - .007f * i,
                            .112f, .136f - .007f * i, -7);
                    for (int i = 0; i < 8; i++)
                    {
                        float a = 45f * i;
                        var dir = Quaternion.Euler(0, a, 0) * Vector3.right;
                        Block(i % 2 * 2, dir.x * .129f, .894f, dir.z * .129f, .28f, .05f, .128f, 18, a);
                        Block(i % 2 * 2, dir.x * .366f, .877f, dir.z * .366f, .264f, .038f, .083f, -29, a);
                    }
                    break;
                case P.Bench:
                    for (int i = 0; i < 4; i++)
                        Block(0, 0, .426f, -.366f + i * .209f, 1, .087f, .19f);
                    for (int j = 0; j < 2; j++)
                        Block(j == 0 ? 0 : 2, 0, .694f + j * .19f, .307f + .055f * j, 1, .157f, .08f, pitch: 16);
                    foreach (int side in new[] { -1, 1 })
                    {
                        Block(1, side * .378f, .205f, -.31f, .072f, .41f, .125f);
                        Block(1, side * .378f, .466f, .315f, .072f, .942f, .113f, pitch: 13);
                        Block(1, side * .378f, .326f, 0, .075f, .108f, .804f);
                    }
                    break;
            }

            mesh.ComputeBounds(out var min, out _);
            for (int i = 0; i < mesh.vertices.Count; i++)
            {
                var p = mesh.vertices[i];
                var n = mesh.normals[i];
                mesh.vertices[i] = Vector3.Scale(scale, p - Vector3.up * min.y);
                mesh.normals[i] = new Vector3(n.x / scale.x, n.y / scale.y, n.z / scale.z).normalized;
            }
            return palette;
        }
    }
}
