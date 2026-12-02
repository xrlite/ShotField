using System.Globalization;
using System.IO;
using System.Text;
using ShotField.RuntimeUI;
using UnityEditor;
using UnityEngine;

namespace ShotField.EditorTools
{
    internal static class Rc2PhysicalAudit
    {
        [MenuItem("ShotField/Verifiers/RC2/Measure physical contacts")]
        private static void Measure()
        {
            if (!Application.isPlaying) throw new System.InvalidOperationException("Use Play Mode.");
            var director = Object.FindAnyObjectByType<TabletopDirector>();
            var rows = new StringBuilder("mode\tobject\tminY\tmaxY\tsupport\tgapMeters\tsupportOverlap\tenabledColliders\tmissingMaterials\n");
            bool mini = director.currentMode == TabletopDirector.ScaleMode.TabletopMini;
            var room = director.sceneRoot1to1;
            var proxy = director.tabletopProxyRoot;
            if (mini)
            {
                var living = proxy.Find("MiniSet_Living");
                var floor = living != null ? living.Find("MiniSet_Floor") : null;
                if (living != null && living.gameObject.activeInHierarchy)
                    foreach (Transform item in living)
                        if (item != floor) Report(rows, "1:20", item, floor);
                var deck = GameObject.Find("[WarmHall]/DirectorTable/Table_Inset")?.transform;
                foreach (var actor in proxy.GetComponentsInChildren<TabletopProxyFollower>())
                    Report(rows, "1:20", actor.transform, deck);
                var dressing = proxy.Find("FilmSetDressing");
                if (dressing != null)
                    foreach (Transform item in dressing)
                        Report(rows, "1:20", item, item.name == "Set_CrateB" ? dressing.Find("Set_CrateA") : deck);
            }
            else
            {
                var floor = room.Find("Floor");
                var table = room.Find("CoffeeTable");
                foreach (Transform item in room)
                {
                    if (!item.gameObject.activeInHierarchy) continue;
                    if (item.GetComponent<ActorNavigator>() != null ||
                        item.name is "CoffeeTable" or "Sofa" or "Chair" or "ShoeCabinet" or "Plant" or "Fridge")
                        Report(rows, "1:1", item, floor);
                    if (item.name is "Envelope" or "Tea" or "TableLamp")
                        Report(rows, "1:1", item, table);
                }
                foreach (var actor in Object.FindObjectsByType<ActorNavigator>())
                    if (!actor.transform.IsChildOf(room)) Report(rows, "1:1", actor.transform, floor);
            }
            foreach (var renderer in Object.FindObjectsByType<Renderer>())
                if (renderer.transform.parent != null && renderer.name.IndexOf("bridge", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    Report(rows, "bridge candidate", renderer.transform, null);

            const string output = "F:/pico/05_验证记录/2026-12/rc2";
            Directory.CreateDirectory(output);
            string path = Path.Combine(output, mini ? "physical_1to20.tsv" : "physical_1to1.tsv");
            File.WriteAllText(path, rows.ToString(), Encoding.UTF8);
            Debug.Log($"[RC2-PHYSICS] mode={director.currentMode} room={room.gameObject.activeInHierarchy} " +
                $"proxy={proxy.gameObject.activeInHierarchy} output={path}");
        }

        private static void Report(StringBuilder rows, string mode, Transform item, Transform support)
        {
            if (!item.gameObject.activeInHierarchy || !TryBounds(item, out var bounds, out int missing)) return;
            int colliders = System.Array.FindAll(item.GetComponentsInChildren<Collider>(), c => c.enabled).Length;
            bool hasSupport = TryBounds(support, out var supportingBounds, out _);
            string overlap = hasSupport ? (bounds.min.x < supportingBounds.max.x && bounds.max.x > supportingBounds.min.x &&
                bounds.min.z < supportingBounds.max.z && bounds.max.z > supportingBounds.min.z).ToString() : "unverified";
            rows.Append(mode).Append('\t').Append(item.name).Append('\t')
                .Append(Number(bounds.min.y)).Append('\t').Append(Number(bounds.max.y)).Append('\t')
                .Append(support != null ? support.name : "unverified").Append('\t')
                .Append(hasSupport ? Number(bounds.min.y - supportingBounds.max.y) : "unverified").Append('\t')
                .Append(overlap).Append('\t').Append(colliders).Append('\t').Append(missing).AppendLine();
        }

        private static bool TryBounds(Transform root, out Bounds bounds, out int missing)
        {
            bounds = default;
            missing = 0;
            bool found = false;
            if (root == null) return false;
            foreach (var renderer in root.GetComponentsInChildren<Renderer>())
            {
                if (!renderer.enabled || renderer is LineRenderer or ParticleSystemRenderer) continue;
                foreach (var material in renderer.sharedMaterials)
                    if (material == null || material.shader == null || material.shader.name == "Hidden/InternalErrorShader")
                        missing++;
                var current = renderer is SkinnedMeshRenderer skin ? MeasureSkin(skin) : renderer.bounds;
                if (!found) bounds = current;
                else bounds.Encapsulate(current);
                found = true;
            }
            return found;
        }

        private static Bounds MeasureSkin(SkinnedMeshRenderer skin)
        {
            var mesh = new Mesh();
            try
            {
                skin.BakeMesh(mesh);
                var vertices = mesh.vertices;
                if (vertices.Length == 0) return skin.bounds;
                var bounds = new Bounds(skin.transform.TransformPoint(vertices[0]), Vector3.zero);
                foreach (var vertex in vertices) bounds.Encapsulate(skin.transform.TransformPoint(vertex));
                return bounds;
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        private static string Number(float value) => value.ToString("F5", CultureInfo.InvariantCulture);
    }
}
