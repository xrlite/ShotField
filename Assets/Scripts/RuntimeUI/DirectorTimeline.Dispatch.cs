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
        private bool _seekingExport;

        internal void SeekForExport(float time)
        {
            _seekingExport = true;
            try { Seek(time); }
            finally { _seekingExport = false; }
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
            if (EditingChain == null || camera == null) return false;
            int index = EditingChain.ClipAt(currentTime, TimelineTrackLayer.Camera, out float localTime);
            for (int i = index; i >= 0; i--)
            {
                var clip = EditingChain.clips[i];
                if (clip == null || clip.primaryLayer != TimelineTrackLayer.Camera) continue;
                var shot = Shots.Find(clip.shotId);
                if (shot?.camera == null) continue;
                shot.camera.ApplyTo(camera);
                if (shot.trajectory?.Count > 0)
                {
                    var pose = shot.trajectory.Evaluate(i == index ? localTime : clip.durationSeconds);
                    camera.transform.SetPositionAndRotation(pose.position, pose.rotation);
                    camera.fieldOfView = pose.fieldOfView;
                }
                return true;
            }
            return false;
        }

        public void DispatchL2ActorTrack()
        {
            Transform recordedActor = null;
            if (actorPlayer != null && actorPlayer.actorTransform != null && actorPlayer.currentTake != null && actorPlayer.currentTake.Count > 0)
            {
                var take = actorPlayer.currentTake;
                var sample = take.Evaluate(NormalizedTime * take.duration);
                recordedActor = actorPlayer.actorTransform;
                recordedActor.SetPositionAndRotation(sample.position, sample.rotation);
            }

            var entry = WelcomeHubProjectState.CurrentMode;
            if (_seekingExport || entry == LaunchEntryMode.NewIdea ||
                (entry == LaunchEntryMode.ContinueProject &&
                 WelcomeHubProjectState.PendingScriptText != WelcomeHubProjectState.LetterDemoScript)) return;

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

            if (playableDirector != null && playableDirector.playableAsset != null)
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
