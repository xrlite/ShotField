using Unity.XR.CoreUtils;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    public partial class TabletopDirector
    {
        [Header("沉浸式入场")]
        [SerializeField] private XROrigin immersiveRig;
        [SerializeField] private Transform immersiveSpawn;

        private Vector3 tabletopRigPosition;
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

                origin.position = tabletopRigPosition;
                hasTabletopRigPose = false;
                LastModeNote = "已回到沙盘站位";
                return;
            }

            tabletopRigPosition = origin.position;
            hasTabletopRigPose = true;
            PlaceAtImmersiveSpawn(origin, immersiveRig.Camera.transform);
            LastModeNote = "已切换至客厅入场位，保留头显追踪高度";
        }

        private void PlaceAtImmersiveSpawn(Transform origin, Transform head)
        {
            // 只平移追踪原点，保留用户当前朝向及追踪高度。
            Vector3 delta = immersiveSpawn.position - head.position;
            delta.y = immersiveSpawn.position.y - origin.position.y;
            origin.position += delta;
        }
    }
}
