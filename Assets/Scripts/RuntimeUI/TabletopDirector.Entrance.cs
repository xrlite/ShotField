using Unity.XR.CoreUtils;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    public partial class TabletopDirector
    {
        [Header("沉浸式入场")]
        [SerializeField] private XROrigin immersiveRig;
        [SerializeField] private Transform immersiveSpawn;

        private Pose tabletopRigPose;
        private bool hasTabletopRigPose;

        internal Transform ImmersiveSpawn => immersiveSpawn;

        private void MoveRigForScaleMode(ScaleMode mode)
        {
            if (!Application.isPlaying || immersiveSpawn == null || immersiveRig == null ||
                immersiveRig.Origin == null || immersiveRig.Camera == null) return;

            var origin = immersiveRig.Origin.transform;
            if (mode == ScaleMode.TabletopMini)
            {
                if (!hasTabletopRigPose) return;

                origin.SetPositionAndRotation(tabletopRigPose.position, tabletopRigPose.rotation);
                hasTabletopRigPose = false;
                LastModeNote = "已回到沙盘站位";
                return;
            }

            tabletopRigPose = new Pose(origin.position, origin.rotation);
            hasTabletopRigPose = true;
            PlaceAtImmersiveSpawn(origin, immersiveRig.Camera.transform);
            LastModeNote = "已切换至客厅入场位，保留头显追踪高度";
        }

        private void PlaceAtImmersiveSpawn(Transform origin, Transform head)
        {
            var forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (forward.sqrMagnitude < 0.001f) forward = origin.forward;

            float yaw = Vector3.SignedAngle(forward, immersiveSpawn.forward, Vector3.up);
            origin.RotateAround(head.position, Vector3.up, yaw);

            // 落点是地面锚点。只改原点位置和水平朝向，保留头显俯仰及追踪视高。
            Vector3 delta = immersiveSpawn.position - head.position;
            delta.y = immersiveSpawn.position.y - origin.position.y;
            origin.position += delta;
        }
    }
}
