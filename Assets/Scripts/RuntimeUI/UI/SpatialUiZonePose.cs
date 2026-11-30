using UnityEngine;

namespace ShotField.RuntimeUI
{
    internal static class SpatialUiZonePose
    {
        private const float CenterClearance = 0.46f;
        private const float NearClearance = 0.81f;

        public static Vector3 HorizontalForward(Transform eyes)
        {
            var forward = Vector3.ProjectOnPlane(eyes.forward, Vector3.up).normalized;
            return forward == Vector3.zero ? Vector3.forward : forward;
        }

        public static void Place(RectTransform zone, Transform eyes, Vector3 target, TabletopDirector table)
        {
            var rotation = Quaternion.LookRotation(target - eyes.position, Vector3.up);
            zone.SetPositionAndRotation(target, rotation);
            if (table == null || table.currentMode != TabletopDirector.ScaleMode.TabletopMini) return;

            var center = table.TabletopAnchor.position;
            for (int i = 0; i < 3; i++)
            {
                bool clear = PushOutside(zone, center, CenterClearance, Vector3.up);
                clear &= PushOutside(zone, eyes.position, NearClearance, zone.forward);
                if (clear) break;
            }
        }

        private static bool PushOutside(RectTransform zone, Vector3 point, float clearance, Vector3 fallback)
        {
            var relative = zone.InverseTransformPoint(point);
            var rect = zone.rect;
            var nearest = new Vector3(Mathf.Clamp(relative.x, rect.xMin, rect.xMax),
                Mathf.Clamp(relative.y, rect.yMin - 22f, rect.yMax), 0f);
            var separation = zone.TransformPoint(nearest) - point;
            float distance = separation.magnitude;
            if (distance >= clearance) return true;

            zone.position += (distance > 0.001f ? separation / distance : fallback) * (clearance - distance);
            return false;
        }
    }
}
