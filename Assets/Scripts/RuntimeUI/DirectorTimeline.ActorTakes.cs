using ShotField.Core;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    public partial class DirectorTimeline
    {
        private Transform _takeActor;
        private string _takeActorId;
        private readonly ActorTakePosePlayback _previewActorPose = new ActorTakePosePlayback();
        private readonly ActorTakePosePlayback _exportActorPose = new ActorTakePosePlayback();

        private bool TryGetProjectActorTake(out ActorTake take, out float localTime)
        {
            take = null;
            localTime = 0f;
            if (EditingChain == null) return false;
            int index = EditingChain.ClipAt(currentTime, TimelineTrackLayer.Actor, out localTime);
            if (index < 0) return false;
            var clip = EditingChain.clips[index];
            if (!IsProjectActorTake(clip)) return false;
            take = clip.actorTake;
            return true;
        }

        private bool IsProjectActorTake(TimelineClipDto clip) =>
            clip != null && clip.primaryLayer == TimelineTrackLayer.Actor &&
            clip.actorTakeProjectId == WelcomeHubProjectState.CurrentProjectId &&
            clip.actorTakeScenePath == gameObject.scene.path && clip.actorTake != null &&
            clip.actorTake.Count > 0 && clip.actorId == clip.actorTake.actorId;

        private bool _poseEditing;
        private Transform _refinedActor;
        private ActorTake _refinedTake;
        private string _refinedProject;

        internal void SetPoseEditing(bool editing)
        {
            _poseEditing = editing;
            if (!editing) return;
            if (isPlaying) Pause();
            _previewActorPose.Dispose();
        }

        internal Transform ResolveRefinementActor(TimelineClipDto clip)
        {
            if (!IsProjectActorTake(clip) || EditingChain?.clips?.Contains(clip) != true) return null;
            return FindTakeActor(clip.actorId);
        }

        internal ActorTake SelectTakeForRefinement(Transform actor, out float localTime)
        {
            if (TryGetProjectActorTake(out var take, out localTime) && FindTakeActor(take.actorId) == actor)
                return take;
            if (TryResolveSavedCameraClip(out var shot, out localTime) && shot.take?.Count > 0 &&
                FindTakeActor(shot.take.actorId) == actor) return shot.take;
            localTime = 0f;
            return GetStagedRefinement(actor) ?? FindLatestTakeForSelection(actor);
        }

        internal void StageRefinedTake(Transform actor, ActorTake take)
        {
            _refinedActor = actor;
            _refinedTake = take.Clone();
            _refinedProject = WelcomeHubProjectState.CurrentProjectId;
        }

        internal string StagedRefinementId => GetStagedRefinement(_refinedActor)?.takeId;

        internal void RestoreStagedRefinement(string takeId)
        {
            _refinedTake = null;
            _refinedActor = null;
            _refinedProject = null;
            if (string.IsNullOrEmpty(takeId) || EditingChain?.clips == null) return;
            var clip = EditingChain.clips.Find(item => IsProjectActorTake(item) && item.actorTake.takeId == takeId);
            if (clip == null) return;
            var actor = FindTakeActor(clip.actorId);
            if (actor != null) StageRefinedTake(actor, clip.actorTake);
        }

        internal void ClearStagedRefinementFor(ActorTake take)
        {
            if (_refinedActor != null && FindTakeActor(take.actorId) == _refinedActor &&
                _refinedProject == WelcomeHubProjectState.CurrentProjectId) _refinedTake = null;
        }

        private ActorTake GetStagedRefinement(Transform actor) =>
            actor != null && actor == _refinedActor && actor.gameObject.scene == gameObject.scene &&
            _refinedProject == WelcomeHubProjectState.CurrentProjectId ? _refinedTake : null;

        internal ActorTake CaptureActorTake()
        {
            var actor = ActorPerformancePanel.ResolveTargetActor();
            var refined = GetStagedRefinement(actor != null ? actor.transform : null);
            if (refined != null) return refined.Clone();
            if (!TryGetProjectActorTake(out var source, out var start) || start >= source.duration - 0.001f)
            {
                source = FindLatestTakeForSelection(ActorSelection.Current?.transform);
                start = 0f;
            }
            if (source == null || FindTakeActor(source.actorId) == null) return null;
            return source.SliceFrom(start);
        }

        private ActorTake FindLatestTakeForSelection(Transform selected)
        {
            if (selected == null || EditingChain?.clips == null) return null;
            for (int i = EditingChain.clips.Count - 1; i >= 0; i--)
            {
                var clip = EditingChain.clips[i];
                if (IsProjectActorTake(clip) && FindTakeActor(clip.actorId) == selected)
                    return clip.actorTake;
            }
            return null;
        }

        private Transform ApplyActorTake(ActorTake take, float time, bool forExport = false)
        {
            var posePlayback = forExport ? _exportActorPose : _previewActorPose;
            var actor = take != null ? FindTakeActor(take.actorId) : null;
            return posePlayback.Apply(actor, take, time, evaluateNow: forExport);
        }

        internal void ReleaseExportActorPose() => _exportActorPose.Dispose();

        private void OnDisable()
        {
            _previewActorPose.Dispose();
            _exportActorPose.Dispose();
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
