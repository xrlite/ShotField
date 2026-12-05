using ShotField.Core;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    public partial class DirectorTimeline
    {
        private Transform _takeActor;
        private string _takeActorId;

        private bool TryGetProjectActorTake(out ActorTake take, out float localTime)
        {
            take = null;
            localTime = 0f;
            if (EditingChain == null) return false;
            int index = EditingChain.ClipAt(currentTime, TimelineTrackLayer.Actor, out localTime);
            if (index < 0) return false;
            var clip = EditingChain.clips[index];
            if (clip.actorTakeProjectId != WelcomeHubProjectState.CurrentProjectId ||
                clip.actorTakeScenePath != gameObject.scene.path || clip.actorTake == null ||
                clip.actorTake.Count == 0 || clip.actorId != clip.actorTake.actorId) return false;
            take = clip.actorTake;
            return true;
        }

        internal ActorTake CaptureActorTake()
        {
            if (!TryGetProjectActorTake(out var source, out var start) || FindTakeActor(source.actorId) == null)
                return null;
            var take = new ActorTake { takeId = source.takeId, actorId = source.actorId };
            var first = source.Evaluate(start);
            take.AddKeyframe(0f, first.position, first.rotation, first.actionTag);
            foreach (var key in source.keyframes)
                if (key.time > start)
                    take.AddKeyframe(key.time - start, key.position, key.rotation, key.actionTag);
            return take;
        }

        private Transform ApplyActorTake(ActorTake take, float time)
        {
            if (take == null || take.Count == 0) return null;
            var actor = FindTakeActor(take.actorId);
            if (actor == null) return null;
            var sample = take.Evaluate(time);
            actor.SetPositionAndRotation(sample.position, sample.rotation);
            return actor;
        }

        private Transform FindTakeActor(string actorId)
        {
            if (string.IsNullOrEmpty(actorId)) return null;
            var scene = gameObject.scene;
            if (_takeActor != null && _takeActorId == actorId && _takeActor.gameObject.scene == scene)
                return _takeActor;

            Transform match = null;
            foreach (var actor in FindObjectsByType<ActorNavigator>(FindObjectsInactive.Include))
            {
                if (actor.gameObject.scene != scene) continue;
                var marker = actor.GetComponent<SemanticMarker>();
                if (actor.actorId != actorId && marker?.markerId != actorId && actor.name != actorId) continue;
                if (match != null) return null;
                match = actor.transform;
            }
            _takeActorId = actorId;
            return _takeActor = match;
        }
    }
}
