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

        internal Transform ImmersiveSpawn => CaseStage != null ? CaseStage.entrance : immersiveSpawn;

        private void MoveRigForScaleMode(ScaleMode mode)
        {
            if (!Application.isPlaying || ImmersiveSpawn == null || immersiveRig == null ||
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
            if (CaseStage == null) ClearImmersiveEntry(immersiveRig.Camera.transform);
            LastModeNote = "已进入片场，保留头显追踪高度";
        }

        private void PlaceAtImmersiveSpawn(Transform origin, Transform head)
        {
            // 案例入口用布景标记决定初始朝向。旋转原点时以眼睛为支点，避免平移头显。
            if (CaseStage != null)
            {
                var current = Vector3.ProjectOnPlane(head.forward, Vector3.up);
                var target = Vector3.ProjectOnPlane(ImmersiveSpawn.forward, Vector3.up);
                if (current.sqrMagnitude > 0.001f && target.sqrMagnitude > 0.001f)
                    origin.RotateAround(head.position, Vector3.up, Vector3.SignedAngle(current, target, Vector3.up));
            }
            Vector3 delta = ImmersiveSpawn.position - head.position;
            delta.y = ImmersiveSpawn.position.y - origin.position.y;
            origin.position += delta;
        }

        private void ClearImmersiveEntry(Transform head)
        {
            if (sceneRoot1to1 == null) return;
            var forward = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
            if (forward.sqrMagnitude < 0.001f) forward = immersiveSpawn.forward;
            foreach (var actor in sceneRoot1to1.GetComponentsInChildren<ActorNavigator>())
            {
                Vector3 separation = Vector3.ProjectOnPlane(actor.transform.position - head.position, Vector3.up);
                if (separation.sqrMagnitude >= 1.6f * 1.6f) continue;
                if (!actor.TryClearEntrance(head.position, forward))
                {
                    Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
                    Vector3 fallback = head.position + forward * 1.9f + right * 0.65f;
                    fallback.y = actor.transform.position.y;
                    actor.transform.position = fallback;
                    Debug.LogWarning($"[StageEntry] fallback stand-in for {actor.name} -> {fallback:F2}");
                }
            }
        }
    }
}
