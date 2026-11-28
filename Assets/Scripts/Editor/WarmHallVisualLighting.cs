#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShotField.EditorTools
{
    internal static partial class WarmHallVisualBuilder
    {
        private static void BuildLight(GameObject root, Material fixture, Material beam)
        {
            var existing = root.transform.Find("KeyLight_Top");
            var lightGo = existing != null ? existing.gameObject : new GameObject("KeyLight_Top");
            if (existing == null) lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 4.20f, 0.15f);
            var light = lightGo.GetComponent<Light>() ?? lightGo.AddComponent<Light>();
            var fillTf = root.transform.Find("WarmFill_Arch");
            if (fillTf != null) Object.DestroyImmediate(fillTf.gameObject);
            light.type = LightType.Spot;
            light.color = new Color(1f, 0.82f, 0.59f);
            light.intensity = 360f;
            light.range = 12f;
            light.spotAngle = 28f;
            light.innerSpotAngle = 18f;
            light.shadows = LightShadows.Soft;
            light.shadowStrength = 0.82f;
            lightGo.transform.LookAt(new Vector3(0f, 0.75f, 0f));
            var fill = new GameObject("WarmFill_Arch");
            fill.transform.SetParent(root.transform, false);
            fill.transform.localPosition = new Vector3(0f, 2.2f, 2.6f);
            var fl = fill.AddComponent<Light>();
            fl.type = LightType.Point;
            fl.color = new Color(1f, 0.72f, 0.42f);
            fl.intensity = 8f;
            fl.range = 7f;
            fl.shadows = LightShadows.None;
            Primitive(root.transform, "CeilingFixture", PrimitiveType.Cylinder,
                new Vector3(0f, 4.18f, 0.15f), CylinderScale(0.16f, 0.025f), fixture);
            const float shaftLength = 3.20f;
            float shaftRadius = Mathf.Tan(light.spotAngle * 0.5f * Mathf.Deg2Rad) * shaftLength;
            var shaft = MeshObject(root.transform, "LightShaft", ConeMesh(shaftLength, shaftRadius), beam,
                root.transform.InverseTransformPoint(lightGo.transform.position + lightGo.transform.forward * (shaftLength * 0.5f)));
            shaft.transform.rotation = Quaternion.FromToRotation(Vector3.up, -lightGo.transform.forward);
            shaft.transform.localScale = Vector3.one;
            shaft.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        }

        private static Mesh ConeMesh(float length, float radius)
        {
            const int segments = 64;
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            for (int i = 0; i <= segments; i++)
            {
                float a = Mathf.PI * 2f * i / segments;
                float x = Mathf.Cos(a), z = Mathf.Sin(a);
                vertices.Add(new Vector3(x * radius, -length * 0.5f, z * radius));
                vertices.Add(new Vector3(0f, length * 0.5f, 0f));
                if (i == segments) continue;
                int n = i * 2;
                triangles.AddRange(new[] { n, n + 1, n + 2 });
            }
            var mesh = new Mesh { name = "WarmHallLightCone" };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            return mesh;
        }
    }
}
#endif
