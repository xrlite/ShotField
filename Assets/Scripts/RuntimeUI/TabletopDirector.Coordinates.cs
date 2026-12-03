using UnityEngine;

namespace ShotField.RuntimeUI
{
    public partial class TabletopDirector
    {
        private TabletopMapManipulator _projectionManipulator;

        internal TabletopMapManipulator GetMapManipulator()
        {
            if (_projectionManipulator == null)
                _projectionManipulator = FindAnyObjectByType<TabletopMapManipulator>();
            return _projectionManipulator;
        }

        private void GetMapProjection(out Vector3 origin, out float scale)
        {
            origin = TabletopAnchor.position;
            scale = float.IsFinite(miniScale) && miniScale > 0.0001f ? miniScale : 0.05f;
            var manipulator = GetMapManipulator();
            if (manipulator == null) return;
            manipulator.GetMapProjection(origin, out origin, out float ratio);
            scale *= ratio;
        }

        public Vector3 WorldToTabletop(Vector3 worldPos)
        {
            GetMapProjection(out var anchor, out var scale);
            Quaternion anchorRot = TabletopAnchor.rotation;
            Vector3 offset = worldPos - (sceneRoot1to1 != null ? sceneRoot1to1.position : Vector3.zero);
            return anchor + (anchorRot * (offset * scale));
        }

        public Vector3 TabletopToWorld(Vector3 tabletopPos)
        {
            GetMapProjection(out var anchor, out var scale);
            Quaternion invAnchorRot = Quaternion.Inverse(TabletopAnchor.rotation);
            Vector3 offset = invAnchorRot * (tabletopPos - anchor);
            return (sceneRoot1to1 != null ? sceneRoot1to1.position : Vector3.zero) + (offset / scale);
        }

        public Quaternion WorldToTabletopRot(Quaternion worldRot) =>
            TabletopAnchor.rotation * worldRot;

        public Quaternion TabletopToWorldRot(Quaternion tabletopRot) =>
            Quaternion.Inverse(TabletopAnchor.rotation) * tabletopRot;

        public void SyncProxyToWorld(Transform proxy, Transform worldTarget)
        {
            if (proxy == null || worldTarget == null) return;
            worldTarget.position = TabletopToWorld(proxy.position);
            worldTarget.rotation = TabletopToWorldRot(proxy.rotation);
        }

        public void SyncWorldToProxy(Transform worldTarget, Transform proxy)
        {
            if (proxy == null || worldTarget == null) return;
            var w = WorldToTabletop(worldTarget.position);
            w.y = proxy.position.y;
            proxy.position = w;
            proxy.rotation = WorldToTabletopRot(worldTarget.rotation);
        }
    }
}
