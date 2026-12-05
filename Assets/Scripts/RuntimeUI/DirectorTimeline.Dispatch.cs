using UnityEngine;
using ShotField.Core;
using ShotField.RuntimeUI.Tabletop;
using ShotField.RuntimeUI.Probes;

namespace ShotField.RuntimeUI
{
    public partial class DirectorTimeline
    {
        [Header("多轨扩展联动 (L3载具 / L5空间探针)")]
        public VehiclePathNavigator vehicleNavigator;
        public SpatialProbeVisualizer probeVisualizer;
        public TimelineChainModel EditingChain { get; set; }
        private ShotLibrary _shots;
        [System.NonSerialized] private ShotData _exportShot;
        private float _exportActorTime;

        internal void SeekForExport(float time, ShotData shot, float shotTime)
        {
            _exportShot = shot;
            _exportActorTime = shotTime;
            try { Seek(time); }
            finally
            {
                _exportShot = null;
            }
        }

        private ShotLibrary Shots => _shots != null ? _shots :
            _shots = FindAnyObjectByType<SpatialWorkbench>(FindObjectsInactive.Include)?.library;

        public bool HasSavedCameraClip => EditingChain?.clips != null &&
            EditingChain.clips.Exists(clip => clip != null && clip.primaryLayer == TimelineTrackLayer.Camera
                && Shots?.Find(clip.shotId)?.savedRevision > 0);

        partial void AutoWireExtensions()
        {
            if (vehicleNavigator == null) vehicleNavigator = FindAnyObjectByType<VehiclePathNavigator>();
            if (probeVisualizer == null) probeVisualizer = FindAnyObjectByType<SpatialProbeVisualizer>();
        }

        public void ApplyCurrentFrame()
        {
            DispatchL1CameraTrack();
            DispatchL2ActorTrack();
            DispatchL3VehicleTrack();
            DispatchL4PlayablesTrack();
            DispatchL5ProbeTrack();
        }

        public void DispatchL1CameraTrack()
        {
            if (ApplySavedCameraClip()) return;
            if (cameraRecorder == null || cameraRecorder.filmCamera == null) return;
            var traj = cameraRecorder.ActiveTrajectory;
            if (traj != null && traj.Count > 0)
            {
                float sampleTime = NormalizedTime * traj.totalDuration;
                var sample = traj.Evaluate(sampleTime);
                cameraRecorder.filmCamera.transform.SetPositionAndRotation(sample.position, sample.rotation);
                cameraRecorder.filmCamera.fieldOfView = sample.fieldOfView;
            }
        }

        private bool ApplySavedCameraClip()
        {
            var camera = Shots?.ShotCamera;
            if (camera == null || !TryResolveSavedCameraClip(out var shot, out var time)) return false;
            shot.camera.ApplyTo(camera);
            if (shot.trajectory?.Count > 0)
            {
                var pose = shot.trajectory.Evaluate(time);
                camera.transform.SetPositionAndRotation(pose.position, pose.rotation);
                camera.fieldOfView = pose.fieldOfView;
            }
            return true;
        }

        private bool TryResolveSavedCameraClip(out ShotData shot, out float time)
        {
            shot = null;
            time = 0f;
            var library = Shots;
            if (EditingChain == null || library == null) return false;
            int index = EditingChain.ClipAt(currentTime, TimelineTrackLayer.Camera, out float localTime);
            for (int i = index; i >= 0; i--)
            {
                var clip = EditingChain.clips[i];
                if (clip == null || clip.primaryLayer != TimelineTrackLayer.Camera) continue;
                var candidate = library.Find(clip.shotId);
                if (candidate?.camera == null) continue;
                shot = candidate;
                time = i == index ? localTime : clip.durationSeconds;
                return true;
            }
            return false;
        }

        public void DispatchL2ActorTrack()
        {
            if (_exportShot != null)
            {
                ApplyActorTake(_exportShot.take, _exportActorTime, forExport: true);
                return;
            }

            if (_poseEditing) return;
            Transform recordedActor = null;
            if (TryGetProjectActorTake(out var take, out var localTime))
                recordedActor = ApplyActorTake(take, localTime);
            else if (TryResolveSavedCameraClip(out var shot, out var shotTime) && shot.take != null)
                recordedActor = ApplyActorTake(shot.take, shotTime);
            else
            {
                _previewActorPose.Dispose();
                if (!Application.isPlaying) recordedActor = ApplyEditorActorPreview();
            }

            if (!UsesCasePlayback()) return;

            if (actorA != null && actorA.transform != recordedActor)
            {
                actorA.transform.position = Sc01PrevisShotData.EvaluateActorA(currentTime);
                actorA.transform.rotation = Sc01PrevisShotData.EvaluateActorARotation(currentTime);
            }
            if (actorB != null && actorB.transform != recordedActor)
            {
                actorB.transform.position = Sc01PrevisShotData.EvaluateActorB(currentTime);
                actorB.transform.rotation = Sc01PrevisShotData.EvaluateActorBRotation(currentTime);
            }
        }

        private Transform ApplyEditorActorPreview()
        {
            var take = actorPlayer?.currentTake;
            var actor = actorPlayer?.actorTransform;
            if (take == null || take.Count == 0 || actor == null) return null;
            var sample = take.Evaluate(NormalizedTime * take.duration);
            actor.SetPositionAndRotation(sample.position, sample.rotation);
            return actor;
        }

        private static bool UsesCasePlayback()
        {
            var entry = WelcomeHubProjectState.CurrentMode;
            return entry == LaunchEntryMode.None || entry == LaunchEntryMode.DemoCase ||
                (entry == LaunchEntryMode.ContinueProject &&
                 WelcomeHubProjectState.PendingScriptText == WelcomeHubProjectState.LetterDemoScript);
        }

        public void DispatchL3VehicleTrack()
        {
            if (vehicleNavigator == null) vehicleNavigator = FindAnyObjectByType<VehiclePathNavigator>();
            if (vehicleNavigator != null)
            {
                vehicleNavigator.EvaluateTrajectory(NormalizedTime);
            }
        }

        public void DispatchL4PlayablesTrack()
        {
            if (videoPlayer != null && videoPlayer.HasSource) videoPlayer.SeekNormalized(NormalizedTime);

            if (_exportShot == null && UsesCasePlayback() && playableDirector != null && playableDirector.playableAsset != null)
            {
                playableDirector.time = currentTime;
                playableDirector.Evaluate();
            }
        }

        public void DispatchL5ProbeTrack()
        {
            if (probeVisualizer == null) probeVisualizer = FindAnyObjectByType<SpatialProbeVisualizer>();
            if (probeVisualizer != null)
            {
                probeVisualizer.RefreshProbes();
            }
        }
    }
}
