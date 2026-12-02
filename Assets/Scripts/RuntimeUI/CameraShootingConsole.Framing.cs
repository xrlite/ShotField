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
                (_stageEntrance == null || _stageEntrance.InverseTransformPoint(target.position).z > 0.45f);
            var selected = ActorPerformancePanel.ResolveTargetActor()?.transform;
            if (InFront(selected)) return selected;
            foreach (var actor in ActorSelection.All)
                if (actor != null && InFront(actor.transform)) return actor.transform;
            return null;
        }
    }
}
