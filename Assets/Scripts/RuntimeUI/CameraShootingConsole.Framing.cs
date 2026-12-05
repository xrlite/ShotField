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

        private System.Collections.Generic.List<Transform> GetFramingActors()
        {
            var actors = new System.Collections.Generic.List<Transform>(4);
            var primary = ResolveFollowTarget();
            if (primary != null) actors.Add(primary);
            foreach (var actor in ActorSelection.All)
                if (actor != null && actor.gameObject.activeInHierarchy && actor.transform != primary)
                    actors.Add(actor.transform);
            return actors;
        }

        private void ComputeSlotPose(int slot, out Vector3 position, out Vector3 lookAt)
        {
            var stage = FindAnyObjectByType<TabletopDirector>()?.CaseStage;
            if (stage != null && stage.cameraMarks != null && slot >= 0 && slot < stage.cameraMarks.Length)
            {
                var mark = stage.cameraMarks[slot];
                if (slot == 2 && TryFrameCaseCloseup(mark, out position, out lookAt)) return;
                position = mark.position;
                lookAt = position + mark.forward * 3f;
                return;
            }

            var actors = GetFramingActors();
            var primary = actors.Count > 0 ? actors[0] : null;
            if (slot == 2 && primary != null)
            {
                lookAt = primary.position + Vector3.up * 1.51f;
                Vector3 toCam = StagePoint(_slotPos[2]) - lookAt;
                toCam.y = 0f;
                if (toCam.sqrMagnitude < 0.01f) toCam = new Vector3(0.4f, 0f, -1f);
                position = KeepInsideStage(lookAt + toCam.normalized * 2.1f + Vector3.up * 0.08f);
                return;
            }

            if (actors.Count > 0)
            {
                Vector3 sum = Vector3.zero;
                int count = 0;
                int limit = slot == 1 ? Mathf.Min(2, actors.Count) : actors.Count;
                for (int i = 0; i < limit; i++) { sum += actors[i].position; count++; }
                var table = GameObject.Find("CoffeeTable");
                lookAt = sum / Mathf.Max(1, count);
                if (slot == 0 && table != null && table.activeInHierarchy)
                    lookAt = Vector3.Lerp(lookAt, table.transform.position, 0.18f);
                lookAt.y = slot == 0 ? 0.95f : 1.18f;
                position = StagePoint(_slotPos[slot]);
                if (TryGetFloorBounds(out var floor))
                {
                    position.x = Mathf.Lerp(floor.min.x, floor.max.x, slot == 0 ? 0.43f : 0.58f);
                    position.z = Mathf.Lerp(floor.min.z, floor.max.z, slot == 0 ? 0.86f : 0.82f);
                }
                return;
            }

            position = KeepInsideStage(StagePoint(_slotPos[slot]));
            lookAt = StagePoint(_slotLook[slot]);
        }

        private void FitPresetActors(Camera camera, int slot)
        {
            if (slot > 1) return;
            var actors = GetFramingActors();
            int count = slot == 1 ? Mathf.Min(2, actors.Count) : actors.Count;
            float requiredTan = 0f;
            const float aspect = ShotField.Core.ShotCameraState.DefaultAspect;
            for (int i = 0; i < count; i++)
            {
                var center = actors[i].position;
                var lowest = center + Vector3.up * (slot == 0 ? 0.06f : 0.9f);
                var highest = center + Vector3.up * 1.72f;
                requiredTan = Mathf.Max(requiredTan, RequiredHalfAngle(camera.transform, lowest, aspect));
                requiredTan = Mathf.Max(requiredTan, RequiredHalfAngle(camera.transform, highest, aspect));
            }
            float fitted = 2f * Mathf.Atan(requiredTan) * Mathf.Rad2Deg;
            camera.fieldOfView = Mathf.Clamp(fitted, camera.fieldOfView, 72f);
        }

        private static float RequiredHalfAngle(Transform camera, Vector3 worldPoint, float aspect)
        {
            Vector3 delta = worldPoint - camera.position;
            float depth = Vector3.Dot(delta, camera.forward);
            if (depth < 0.12f) return 0f;
            float horizontal = (Mathf.Abs(Vector3.Dot(delta, camera.right)) + 0.22f) / (aspect * 0.86f);
            float vertical = (Mathf.Abs(Vector3.Dot(delta, camera.up)) + 0.05f) / 0.88f;
            return Mathf.Max(horizontal, vertical) / depth;
        }

        private string DescribeLens(Camera camera)
        {
            float focal = FocalLengths[FocalIndex];
            float nominal = 2f * Mathf.Atan(12f / focal) * Mathf.Rad2Deg;
            return camera != null && camera.fieldOfView > nominal + 0.1f
                ? $"自动取景 {camera.fieldOfView:0}°"
                : $"{focal:0}mm";
        }

        private static Vector3 KeepInsideStage(Vector3 position)
        {
            if (!TryGetFloorBounds(out var floor)) return position;
            const float wallClearance = 0.22f;
            position.x = Mathf.Clamp(position.x, floor.min.x + wallClearance, floor.max.x - wallClearance);
            position.z = Mathf.Clamp(position.z, floor.min.z + wallClearance, floor.max.z - wallClearance);
            return position;
        }

        private static bool TryGetFloorBounds(out Bounds bounds)
        {
            bounds = default;
            var tabletop = FindAnyObjectByType<TabletopDirector>();
            var surface = tabletop?.sceneRoot1to1?.GetComponentInChildren<Unity.AI.Navigation.NavMeshSurface>();
            if (surface == null || !surface.TryGetComponent<Collider>(out var floor)) return false;
            bounds = floor.bounds;
            return bounds.size.x > 0.5f && bounds.size.z > 0.5f;
        }

        internal static void EnsureStudioClearFlags(Camera cam)
        {
            if (cam == null || cam == Camera.main) return;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.03f, 0.028f, 0.025f, 1f);
        }
    }
}
