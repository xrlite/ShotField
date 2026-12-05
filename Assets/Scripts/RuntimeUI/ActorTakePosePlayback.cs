using System;
using ShotField.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ShotField.RuntimeUI
{
    internal sealed class ActorTakePosePlayback : IDisposable
    {
        private Transform _actor;
        private HumanoidThreePointIkDriver _driver;
        private PerformancePoseFrame _previousGoals;
        private bool _previousActive;

        internal Transform Apply(Transform actor, ActorTake take, float time, bool evaluateNow = false)
        {
            if (actor != _actor) Dispose();
            if (actor == null || take == null || take.Count == 0)
            {
                Dispose();
                return null;
            }

            var root = take.Evaluate(time);
            actor.SetPositionAndRotation(root.position, root.rotation);
            if (!take.TrySamplePose(time, out var pose) || pose.Targets == PerformanceTargets.None)
            {
                Dispose();
                return actor;
            }

            if (_actor == null)
            {
                _actor = actor;
                _driver = HumanoidThreePointIkDriver.ForActor(actor);
                if (_driver != null)
                {
                    _previousGoals = _driver.ReadGoals();
                    _previousActive = _driver.ikActive;
                }
            }
            if (_driver != null)
            {
                _driver.ApplyGoals(pose);
                if (evaluateNow) _driver.EvaluateForCapture(0f);
            }
            return actor;
        }

        public void Dispose()
        {
            if (_driver != null)
            {
                _driver.ApplyGoals(_previousGoals);
                _driver.ikActive = _previousActive;
            }
            _actor = null;
            _driver = null;
        }

        internal static Transform FindActor(ActorTake take, Scene scene)
        {
            if (take == null || take.Count == 0 || string.IsNullOrWhiteSpace(take.actorId)) return null;
            foreach (var marker in SemanticMarker.All())
            {
                if (marker.gameObject.scene != scene ||
                    (marker.kind != SemanticMarker.Kind.ActorPrimary && marker.kind != SemanticMarker.Kind.ActorSecondary))
                    continue;
                if (marker.markerId == take.actorId || marker.gameObject.name == take.actorId ||
                    (marker.TryGetComponent<ActorNavigator>(out var actor) && actor.actorId == take.actorId))
                    return marker.transform;
            }
            return null;
        }
    }
}
