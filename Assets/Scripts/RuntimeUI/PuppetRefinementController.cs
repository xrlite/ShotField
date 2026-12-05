using System.Collections.Generic;
using ShotField.Core;
using UnityEngine;
using UnityEngine.XR.Hands;

namespace ShotField.RuntimeUI
{
    public enum BoneControlOwner { None, Playback, PossessLive, PuppetEdit }

    /// <summary>木偶式表演精修控制器：暂停时刻微调根朝向、手部IK、脚底接地与能力探测，严格互斥控制权。</summary>
    public sealed class PuppetRefinementController : MonoBehaviour
    {
        public BoneControlOwner ControlOwner { get; private set; } = BoneControlOwner.None;
        public bool IsEditing => ControlOwner == BoneControlOwner.PuppetEdit;
        public float EditNormalizedTime { get; private set; }

        private GameObject _actor;
        private HumanoidThreePointIkDriver _ik;
        private ActorPerformanceClip _originalClip;
        private ActorPerformanceClip _workingClip;
        private PerformancePoseFrame _editFrame;
        private int _editIndex;

        public static string ProbeTrackingCapabilities()
        {
            var subsystems = new List<XRHandSubsystem>();
            SubsystemManager.GetSubsystems(subsystems);
            bool handSubsystem = subsystems.Count > 0;
            bool handRunning = false;
            foreach (var s in subsystems) if (s != null && s.running) { handRunning = true; break; }
            bool picoMotionType = System.Type.GetType("Unity.XR.PXR.PXR_MotionTracking, Unity.XR.PICO") != null;
            bool picoEyeType = System.Type.GetType("Unity.XR.PXR.PXR_EyeTracking, Unity.XR.PICO") != null;
            return $"xrHands={handSubsystem}(run={handRunning}) picoBody={picoMotionType} picoEye={picoEyeType}";
        }

        public bool BeginEdit(GameObject actor, ActorPerformanceClip clip, float normalizedTime)
        {
            if (actor == null || clip == null || clip.Count == 0) return false;
            if (ControlOwner == BoneControlOwner.PossessLive) return false;

            _actor = actor;
            _ik = actor.GetComponent<HumanoidThreePointIkDriver>() ?? actor.AddComponent<HumanoidThreePointIkDriver>();
            _originalClip = clip;
            _workingClip = CloneClip(clip);
            EditNormalizedTime = Mathf.Clamp01(normalizedTime);
            _editIndex = Mathf.Clamp(Mathf.RoundToInt(EditNormalizedTime * (_workingClip.Count - 1)), 0, _workingClip.Count - 1);
            _editFrame = _workingClip.frames[_editIndex];

            ControlOwner = BoneControlOwner.PuppetEdit;
            _ik.ApplyFrame(_editFrame);
            return true;
        }

        public void NudgeRoot(Vector3 deltaPos, float deltaYawDeg)
        {
            if (!IsEditing || _actor == null) return;
            _editFrame.rootPosition += deltaPos;
            _editFrame.rootRotation = Quaternion.Euler(0f, deltaYawDeg, 0f) * _editFrame.rootRotation;
            ApplyCurrentFrame();
        }

        public void NudgeHand(bool rightHand, Vector3 deltaPos)
        {
            if (!IsEditing || _ik == null) return;
            if (rightHand) _editFrame.rightHandPosition += deltaPos;
            else _editFrame.leftHandPosition += deltaPos;
            ApplyCurrentFrame();
        }

        public bool SnapFeetToGround(float maxProbeDistance = 2.0f)
        {
            if (!IsEditing || _actor == null) return false;
            Vector3 origin = _editFrame.rootPosition + Vector3.up * 0.5f;
            if (!Physics.Raycast(origin, Vector3.down, out var hit, maxProbeDistance)) return false;
            float dy = hit.point.y - _editFrame.rootPosition.y;
            _editFrame.rootPosition.y = hit.point.y;
            _editFrame.headPosition.y += dy;
            _editFrame.leftHandPosition.y += dy;
            _editFrame.rightHandPosition.y += dy;
            ApplyCurrentFrame();
            return true;
        }

        public ActorPerformanceClip SaveEdit()
        {
            if (!IsEditing || _workingClip == null || _originalClip == null) return null;
            _workingClip.frames[_editIndex] = _editFrame;
            _originalClip.frames = new List<PerformancePoseFrame>(_workingClip.frames);
            ReleaseControl();
            return _originalClip;
        }

        public void CancelEdit()
        {
            if (!IsEditing) return;
            if (_originalClip != null && _editIndex >= 0 && _editIndex < _originalClip.Count && _ik != null)
                _ik.ApplyFrame(_originalClip.frames[_editIndex]);
            ReleaseControl();
        }

        private void ApplyCurrentFrame()
        {
            if (_workingClip != null && _editIndex >= 0 && _editIndex < _workingClip.Count)
                _workingClip.frames[_editIndex] = _editFrame;
            _ik?.ApplyFrame(_editFrame);
        }

        private void ReleaseControl()
        {
            ControlOwner = BoneControlOwner.None;
            if (_ik != null) _ik.ikActive = false;
        }

        private static ActorPerformanceClip CloneClip(ActorPerformanceClip src) =>
            new ActorPerformanceClip
            {
                clipId = src.clipId + "_edit",
                actorId = src.actorId,
                duration = src.duration,
                scaleRatio = src.scaleRatio,
                frames = new List<PerformancePoseFrame>(src.frames)
            };
    }
}
