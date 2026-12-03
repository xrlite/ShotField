using UnityEngine;

namespace ShotField.RuntimeUI
{
    public sealed partial class CameraShootingConsole
    {
        private Vector3 StagePoint(Vector3 local)
        {
            if (_stageEntrance == null) _stageEntrance = FindAnyObjectByType<TabletopDirector>()?.ImmersiveSpawn;
            return _stageEntrance != null ? _stageEntrance.TransformPoint(local) : local;
        }

        private Transform ResolveFollowTarget()
        {
            bool InFront(Transform target) => target != null && target.gameObject.activeInHierarchy &&
                (_stageEntrance == null || _stageEntrance.InverseTransformPoint(target.position).z > 0.35f);
            var selected = ActorPerformancePanel.ResolveTargetActor()?.transform;
            if (InFront(selected)) return selected;
            foreach (var actor in ActorSelection.All)
                if (actor != null && InFront(actor.transform)) return actor.transform;
            return null;
        }

        private void ComputeSlotPose(int slot, out Vector3 position, out Vector3 lookAt)
        {
            var actors = new System.Collections.Generic.List<Transform>(4);
            var primary = ResolveFollowTarget();
            if (primary != null) actors.Add(primary);
            foreach (var actor in ActorSelection.All)
                if (actor != null && actor.gameObject.activeInHierarchy && actor.transform != primary)
                    actors.Add(actor.transform);

            if (slot == 2 && primary != null)
            {
                lookAt = primary.position + Vector3.up * 1.28f;
                Vector3 toCam = StagePoint(_slotPos[2]) - lookAt;
                toCam.y = 0f;
                if (toCam.sqrMagnitude < 0.01f) toCam = new Vector3(0.4f, 0f, -1f);
                position = lookAt + toCam.normalized * 1.85f + Vector3.up * 0.08f;
                position.x = Mathf.Clamp(position.x, -2.8f, 2.8f);
                position.z = Mathf.Clamp(position.z, -0.4f, 3.2f);
                return;
            }

            if (actors.Count > 0)
            {
                Vector3 sum = Vector3.zero;
                int count = 0;
                int limit = slot == 1 ? Mathf.Min(2, actors.Count) : actors.Count;
                for (int i = 0; i < limit; i++) { sum += actors[i].position; count++; }
                var table = GameObject.Find("CoffeeTable");
                if (slot == 0 && table != null && table.activeInHierarchy) { sum += table.transform.position; count++; }
                lookAt = sum / Mathf.Max(1, count);
                lookAt.y = slot == 0 ? 0.95f : 1.18f;
                position = StagePoint(_slotPos[slot]);
                return;
            }

            position = StagePoint(_slotPos[slot]);
            lookAt = StagePoint(_slotLook[slot]);
        }

        internal static void EnsureStudioClearFlags(Camera cam)
        {
            if (cam == null || cam == Camera.main) return;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.03f, 0.028f, 0.025f, 1f);
        }
    }
}
