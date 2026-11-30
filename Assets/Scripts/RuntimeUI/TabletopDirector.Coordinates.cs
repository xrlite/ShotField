using UnityEngine;

namespace ShotField.RuntimeUI
{
    public partial class TabletopDirector
    {
        public Vector3 WorldToTabletop(Vector3 worldPos)
        {
            Vector3 anchor = TabletopAnchor.position;
            Quaternion anchorRot = TabletopAnchor.rotation;
            Vector3 offset = worldPos - (sceneRoot1to1 != null ? sceneRoot1to1.position : Vector3.zero);
            return anchor + (anchorRot * (offset * miniScale));
        }

        public Vector3 TabletopToWorld(Vector3 tabletopPos)
        {
            Vector3 anchor = TabletopAnchor.position;
            Quaternion invAnchorRot = Quaternion.Inverse(TabletopAnchor.rotation);
            Vector3 offset = invAnchorRot * (tabletopPos - anchor);
            return (sceneRoot1to1 != null ? sceneRoot1to1.position : Vector3.zero) + (offset / (miniScale > 0.0001f ? miniScale : 0.05f));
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
