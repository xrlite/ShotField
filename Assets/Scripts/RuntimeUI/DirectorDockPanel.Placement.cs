using UnityEngine;

namespace ShotField.RuntimeUI
{
    public sealed partial class DirectorDockPanel
    {
        internal void PlaceForEye(Vector3 eyePosition)
        {
            if (eyePosition.y < 0.30f || eyePosition.sqrMagnitude < 0.01f) return;
            // 2026-12-04：ScaleToggleCapsule 每帧都会调本方法，面板因此被钉死在固定位。
            // 用户一旦亲手抓过或点过「居中」，就把位置交还给用户，不再自动摆位。
            var grab = GetComponent<DirectorDockGrab>();
            if (grab != null && grab.ManualPlacement) return;
            var parent = transform.parent;
            if (parent == null) return;
            var yaw = Quaternion.Euler(0f, 12f, 0f);
            var position = eyePosition + yaw * (parent.position - eyePosition) + Vector3.up * 0.10f;
            var rotation = yaw * parent.rotation;
            var camera = Camera.main;
            if (camera != null && _panel != null)
            {
                var center = PanelPoint(position, rotation, Vector3.zero);
                position += ViewportCorrection(camera, center, 0.32f, 0.65f, 0.36f, 0.62f);
                if (IsOpen && TryGetPanelBlocker(camera, position, rotation, out var hit) &&
                    hit.collider.GetComponentInParent<ActorNavigator>() != null)
                    position += Vector3.up * 0.16f;
                if (IsOpen)
                {
                    for (int attempt = 0; attempt < 3 && TryGetPanelBlocker(camera, position, rotation, out _); attempt++)
                    {
                        center = PanelPoint(position, rotation, Vector3.zero);
                        var offset = center - eyePosition;
                        float step = Mathf.Clamp(offset.magnitude - 0.55f, 0f, 0.14f);
                        position -= offset.normalized * step;
                    }
                }
            }
            transform.SetPositionAndRotation(position, rotation);
        }

        private Vector3 PanelPoint(Vector3 position, Quaternion rotation, Vector3 panelLocalOffset)
        {
            var point = _panel.transform.localPosition + panelLocalOffset;
            return position + rotation * Vector3.Scale(point, transform.lossyScale);
        }

        private bool TryGetPanelBlocker(Camera camera, Vector3 position, Quaternion rotation, out RaycastHit hit)
        {
            var eye = camera.transform.position;
            var rightHand = eye + camera.transform.right * 0.20f - camera.transform.up * 0.22f;
            for (int i = -1; i <= 1; i++)
            {
                var point = PanelPoint(position, rotation, new Vector3(i * 245f, -97f, 0f));
                var fromEye = point - eye;
                if (Physics.Raycast(eye, fromEye.normalized, out hit, fromEye.magnitude,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return true;
                var fromHand = point - rightHand;
                if (Physics.Raycast(rightHand, fromHand.normalized, out hit, fromHand.magnitude,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return true;
            }
            hit = default;
            return false;
        }

        internal static Vector3 ViewportCorrection(Camera camera, Vector3 center, float minY, float maxY,
            float minX = 0f, float maxX = 1f)
        {
            var projected = camera.WorldToViewportPoint(center);
            if (projected.z <= 0.1f) return Vector3.zero;
            float desiredX = Mathf.Clamp(projected.x, minX, maxX);
            float desiredY = Mathf.Clamp(projected.y, minY, maxY);
            if (Mathf.Approximately(desiredX, projected.x) && Mathf.Approximately(desiredY, projected.y))
                return Vector3.zero;
            return camera.ViewportToWorldPoint(new Vector3(desiredX, desiredY, projected.z)) - center;
        }
    }
}
