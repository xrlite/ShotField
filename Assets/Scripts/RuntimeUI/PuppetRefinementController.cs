using System;
using System.Collections.Generic;
using ShotField.Core;
using UnityEngine;
using UnityEngine.XR.Hands;

namespace ShotField.RuntimeUI
{
    public enum BoneControlOwner { None, Playback, PossessLive, PuppetEdit }
    internal enum PuppetPoseTarget { Root, Head, LeftHand, RightHand }

    public sealed class PuppetRefinementController : MonoBehaviour
    {
        public BoneControlOwner ControlOwner { get; private set; }
        public bool IsEditing => ControlOwner == BoneControlOwner.PuppetEdit;
        public float EditNormalizedTime => _workingClip != null && _workingClip.duration > 0f ? FrameTime / _workingClip.duration : 0f;
        internal int FrameNumber => _editIndex + 1;
        internal int FrameCount => _workingClip?.Count ?? 0;
        internal float FrameTime => _editFrame.time;
        private GameObject _actor;
        private HumanoidThreePointIkDriver _ik;
        private ActorPerformanceClip _workingClip;
        private PerformancePoseFrame _editFrame;
        private PerformancePoseFrame _priorGoals;
        private Pose _priorRoot;
        private bool _priorIkActive;
        private int _editIndex;

        public static string ProbeTrackingCapabilities()
        {
            var subsystems = new List<XRHandSubsystem>();
            SubsystemManager.GetSubsystems(subsystems);
            bool handRunning = subsystems.Exists(s => s != null && s.running);
            var devices = new List<UnityEngine.XR.InputDevice>();
            UnityEngine.XR.InputDevices.GetDevices(devices);
            bool eyeData = devices.Exists(d => d.isValid && d.TryGetFeatureValue(UnityEngine.XR.CommonUsages.eyesData, out _));
#if ENABLE_PICO_OPENXR_SDK
            bool bodyFeature = Application.isEditor || ByteDance.PICO.OpenXR.BodyTrackingFeature.isEnable;
            bool passthroughFeature = Application.isEditor || ByteDance.PICO.OpenXR.PassthroughFeature.isExtensionEnable;
#else
            bool bodyFeature = false, passthroughFeature = false;
#endif
            return $"xrHands={subsystems.Count > 0}(run={handRunning}) eyesData={eyeData} picoBody={bodyFeature} picoVst={passthroughFeature}";
        }

        public bool BeginEdit(GameObject actor, ActorPerformanceClip clip, float normalizedTime)
        {
            if (actor == null || clip == null || clip.Count == 0 || IsEditing) return false;
            _ik = HumanoidThreePointIkDriver.ForActor(actor.transform);
            if (_ik == null) return false;
            _actor = actor;
            _priorRoot = new Pose(actor.transform.position, actor.transform.rotation);
            _priorGoals = _ik.ReadGoals();
            _priorIkActive = _ik.ikActive;
            _workingClip = new ActorPerformanceClip
            {
                clipId = "Pose_" + Guid.NewGuid().ToString("N"), actorId = clip.actorId, duration = clip.duration,
                scaleRatio = clip.scaleRatio, frames = new List<PerformancePoseFrame>(clip.frames)
            };
            float time = Mathf.Clamp01(normalizedTime) * clip.duration;
            KeyframeTrack.FindSegment(clip.frames, f => f.time, time, out int a, out int b, out float blend);
            ControlOwner = BoneControlOwner.PuppetEdit;
            SelectFrame(blend < 0.5f ? a : b);
            return true;
        }

        internal void StepFrame(int delta)
        {
            if (IsEditing) SelectFrame(_editIndex + delta);
        }

        private void SelectFrame(int index)
        {
            _editIndex = Mathf.Clamp(index, 0, _workingClip.Count - 1);
            _editFrame = _workingClip.frames[_editIndex];
            _ik.ApplyFrame(_editFrame);
        }

        public void NudgeRoot(Vector3 deltaPos, float deltaYawDeg)
        {
            if (!IsEditing || _actor == null) return;
            var turn = Quaternion.Euler(0f, deltaYawDeg, 0f);
            var root = _editFrame.rootPosition;
            _editFrame.headPosition = root + deltaPos + turn * (_editFrame.headPosition - root);
            _editFrame.leftHandPosition = root + deltaPos + turn * (_editFrame.leftHandPosition - root);
            _editFrame.rightHandPosition = root + deltaPos + turn * (_editFrame.rightHandPosition - root);
            _editFrame.headRotation = turn * _editFrame.headRotation;
            _editFrame.leftHandRotation = turn * _editFrame.leftHandRotation;
            _editFrame.rightHandRotation = turn * _editFrame.rightHandRotation;
            _editFrame.rootPosition += deltaPos;
            _editFrame.rootRotation = turn * _editFrame.rootRotation;
            ApplyCurrentFrame();
        }

        public void NudgeHand(bool rightHand, Vector3 deltaPos)
        {
            if (!IsEditing || _ik == null) return;
            var bone = rightHand ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand;
            var target = rightHand ? PerformanceTargets.RightHand : PerformanceTargets.LeftHand;
            var hand = _ik.Animator.GetBoneTransform(bone);
            if (hand == null) return;
            bool alreadyTracked = (_editFrame.Targets & target) != 0;
            if (rightHand)
            {
                _editFrame.rightHandPosition = (alreadyTracked ? _editFrame.rightHandPosition : hand.position) + deltaPos;
                if (!alreadyTracked) _editFrame.rightHandRotation = hand.rotation;
            }
            else
            {
                _editFrame.leftHandPosition = (alreadyTracked ? _editFrame.leftHandPosition : hand.position) + deltaPos;
                if (!alreadyTracked) _editFrame.leftHandRotation = hand.rotation;
            }
            EnableTarget(target);
            ApplyCurrentFrame();
        }

        internal void NudgeLocal(PuppetPoseTarget target, Vector3 direction)
        {
            if (!IsEditing || _ik == null) return;
            var delta = _editFrame.rootRotation * direction * 0.02f;
            switch (target)
            {
                case PuppetPoseTarget.Root: NudgeRoot(delta, 0f); break;
                case PuppetPoseTarget.Head: TurnHead(-direction.y * 5f, direction.x * 5f); break;
                case PuppetPoseTarget.LeftHand: NudgeHand(false, delta); break;
                case PuppetPoseTarget.RightHand: NudgeHand(true, delta); break;
            }
        }

        private void TurnHead(float pitch, float yaw)
        {
            var head = _ik.Animator.GetBoneTransform(HumanBodyBones.Head);
            if (head == null) return;
            if (!_editFrame.hasExplicitTargets || (_editFrame.Targets & PerformanceTargets.Head) == 0)
                _editFrame.headRotation = Quaternion.LookRotation(_editFrame.rootRotation * Vector3.forward);
            _editFrame.headPosition = head.position;
            _editFrame.headRotation = Quaternion.AngleAxis(yaw, Vector3.up) *
                _editFrame.headRotation * Quaternion.Euler(pitch, 0f, 0f);
            EnableTarget(PerformanceTargets.Head);
            ApplyCurrentFrame();
        }

        private void EnableTarget(PerformanceTargets target)
        {
            if (!_editFrame.hasExplicitTargets && target != PerformanceTargets.Head)
            {
                var view = _editFrame.headPosition - _editFrame.rootPosition - Vector3.up * 1.6f;
                _editFrame.headRotation = view.sqrMagnitude > 0.001f
                    ? Quaternion.LookRotation(view) : _editFrame.rootRotation;
            }
            _editFrame.trackedTargets = _editFrame.Targets | target;
            _editFrame.hasExplicitTargets = true;
        }

        public bool SnapFeetToGround(float maxProbeDistance = 2f)
        {
            if (!IsEditing || _actor == null) return false;
            var root = _editFrame.rootPosition;
            var hits = Physics.RaycastAll(root + Vector3.up * 0.3f, Vector3.down,
                Mathf.Min(maxProbeDistance, 0.65f), Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float closest = float.PositiveInfinity;
            float dy = 0f;
            foreach (var hit in hits)
            {
                if (hit.collider.transform.IsChildOf(_actor.transform) || hit.normal.y < 0.6f ||
                    hit.collider.GetComponentInParent<Canvas>() != null || hit.distance >= closest) continue;
                closest = hit.distance;
                dy = hit.point.y - root.y;
            }
            if (float.IsPositiveInfinity(closest)) return false;
            NudgeRoot(Vector3.up * dy, 0f);
            return true;
        }
        public ActorPerformanceClip SaveEdit()
        {
            if (!IsEditing) return null;
            var clip = _workingClip;
            CancelEdit();
            return clip;
        }
        public void CancelEdit()
        {
            if (!IsEditing) return;
            if (_actor != null) _actor.transform.SetPositionAndRotation(_priorRoot.position, _priorRoot.rotation);
            if (_ik != null) { _ik.ApplyGoals(_priorGoals); _ik.ikActive = _priorIkActive; }
            ControlOwner = BoneControlOwner.None;
            _workingClip = null;
            _actor = null;
            _ik = null;
        }
        private void OnDisable() => CancelEdit();
        private void ApplyCurrentFrame() { _workingClip.frames[_editIndex] = _editFrame; _ik.ApplyFrame(_editFrame); }
    }
}
