using UnityEngine;
using UnityEngine.Rendering;

namespace ShotField.RuntimeUI
{
    public sealed partial class ActorStageGrab
    {
        private static Shader Lit()
            => Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

        private void BuildVisuals()
        {
            _handleRoot = new GameObject("ActorGrabVisuals");
            _handleRoot.transform.SetParent(transform, false);

            _handleMat = new Material(Lit()) { name = "MAT_GrabHandle" };
            _handleMat.SetColor("_BaseColor", idleColor);
            if (_handleMat.HasProperty("_Smoothness")) _handleMat.SetFloat("_Smoothness", 0.6f);

            _lineMat = new Material(Lit()) { name = "MAT_GrabLine" };
            _lineMat.SetColor("_BaseColor", idleColor);

            // Unlit 保留青色色相，避免场景暖光把选中态洗成白色。
            var unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Lit();
            _spotMat = new Material(unlit) { name = "MAT_GrabSpot" };
            _spotMat.SetColor("_BaseColor", idleColor);
            if (_spotMat.HasProperty("_Color")) _spotMat.SetColor("_Color", idleColor);

            _handle = GameObject.CreatePrimitive(PrimitiveType.Sphere).transform;
            _handle.name = "GrabHandle";
            _handle.SetParent(_handleRoot.transform, false);
            _handle.localScale = Vector3.one * handleDiameter;
            Kill(_handle.gameObject);
            _handle.GetComponent<Renderer>().sharedMaterial = _handleMat;

            _spot = GameObject.CreatePrimitive(PrimitiveType.Cylinder).transform;
            _spot.name = "GrabSpot";
            _spot.SetParent(_handleRoot.transform, false);
            _spot.localScale = new Vector3(spotDiameter, 0.0015f, spotDiameter);
            Kill(_spot.gameObject);
            _spot.GetComponent<Renderer>().sharedMaterial = _spotMat;

            var lineGo = new GameObject("GrabLine");
            lineGo.transform.SetParent(_handleRoot.transform, false);
            _line = lineGo.AddComponent<LineRenderer>();
            _line.useWorldSpace = true;
            _line.positionCount = 2;
            _line.startWidth = lineWidth;
            _line.endWidth = lineWidth;
            _line.shadowCastingMode = ShadowCastingMode.Off;
            _line.receiveShadows = false;
            _line.sharedMaterial = _lineMat;

            _handleRoot.SetActive(false);
        }

        private static void Kill(GameObject go)
        {
            var c = go.GetComponent<Collider>();
            if (c != null) Destroy(c);
        }
    }
}
