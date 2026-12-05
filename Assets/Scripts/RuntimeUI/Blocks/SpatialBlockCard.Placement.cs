using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

namespace ShotField.RuntimeUI
{
    public sealed partial class SpatialBlockCard
    {
        public void SetDistance(float distance)
        {
            if (HeadAnchor == null) return;
            CurrentDistance = Mathf.Clamp(distance, MinDistance, MaxDistance);
            if (Slot != null)
            {
                Slot.preferredDistance = CurrentDistance;
                Slot.HasUserPlacement = true;
            }
            Vector3 dir = transform.position - HeadAnchor.position;
            if (dir.sqrMagnitude < 0.0001f) dir = HeadAnchor.forward;
            transform.position = HeadAnchor.position + dir.normalized * CurrentDistance; FaceHead();
        }
        internal void RestoreDefaultDistance(float distance)
        {
            CurrentDistance = distance;
            if (Slot == null) return;
            Slot.preferredDistance = distance;
            Slot.HasUserPlacement = false;
        }
        public void Snap()
        {
            if (DistanceSteps == null || DistanceSteps.Length == 0) return;
            float nearest = DistanceSteps[0]; float delta = Mathf.Abs(CurrentDistance - nearest);
            for (int i = 1; i < DistanceSteps.Length; i++)
            {
                float candidate = Mathf.Abs(CurrentDistance - DistanceSteps[i]);
                if (candidate < delta) { nearest = DistanceSteps[i]; delta = candidate; }
            }
            SetDistance(nearest);
        }
        public void RebindHead(Transform head)
        {
            HeadAnchor = head;
            if (Canvas != null && head != null && head.TryGetComponent<Camera>(out var camera))
                Canvas.worldCamera = camera;
            if (IsOpen) Layout();
        }

        public void FaceHead()
        {
            if (HeadAnchor == null) return;
            Vector3 away = transform.position - HeadAnchor.position; away.y = 0f;
            if (away.sqrMagnitude > 0.0001f) transform.rotation = Quaternion.LookRotation(away.normalized, Vector3.up);
        }
        private void OnGrabEnter(SelectEnterEventArgs args)
        {
            _grabStart = new Pose(transform.position, transform.rotation);
            IsGrabbed = true;
        }
        private void OnGrabExit(SelectExitEventArgs args)
        {
            IsGrabbed = false;
            if (args.isCanceled)
            {
                transform.SetPositionAndRotation(_grabStart.position, _grabStart.rotation);
                return;
            }
            if (HeadAnchor == null) return;
            SetDistance(Vector3.Distance(HeadAnchor.position, transform.position));
        }
    }
}
