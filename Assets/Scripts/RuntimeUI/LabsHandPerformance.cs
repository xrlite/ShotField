using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Hands;

namespace ShotField.RuntimeUI
{
    [DefaultExecutionOrder(-60)]
    internal sealed class LabsHandPerformance : MonoBehaviour
    {
        private readonly List<XRHandSubsystem> _subsystems = new List<XRHandSubsystem>();
        private XRHandSubsystem _hands;
        private ActorPossessionController _possession;
        private Transform _trackingSpace, _left, _right;
        private bool _recording;

        public string Toggle()
        {
            if (_recording)
            {
                Finish(true);
                return "已结束录制，可查看表演回放";
            }

            var tabletop = FindAnyObjectByType<TabletopDirector>();
            if (tabletop == null || tabletop.currentMode != TabletopDirector.ScaleMode.Immersive1to1)
                return "请先进入 1:1 片场";
            _possession = FindAnyObjectByType<ActorPossessionController>();
            var performance = FindAnyObjectByType<ActorPerformancePanel>();
            if (_possession == null || performance == null) return "表演暂不可用";
            if (_possession.IsRecording) return "请先结束当前表演";

            var camera = Camera.main;
            _trackingSpace = camera != null ? camera.transform.parent : null;
            if (_trackingSpace == null || !ResolveHands(out var leftPose, out var rightPose))
                return "请打开手部追踪并让双手进入视野";

            if (_left == null) BindAnchors();
            Apply(_left, leftPose);
            Apply(_right, rightPose);
            string result = performance.TogglePossessRecord(_left, _right);
            _recording = _possession.IsRecording;
            return _recording ? "正在录制双手动作，再点一次结束" : result;
        }

        public void Finish(bool replay)
        {
            if (!_recording) return;
            _recording = false;
            if (_possession == null || !_possession.IsRecording) return;
            _possession.StopRecording();
            if (replay) _possession.StartReplay(_possession.activeClip);
            else _possession.Unpossess();
        }

        private void Update()
        {
            if (!_recording) return;
            if (_possession == null || !_possession.IsRecording || _trackingSpace == null ||
                !ResolveHands(out var leftPose, out var rightPose))
            {
                Finish(true);
                return;
            }

            Apply(_left, leftPose);
            Apply(_right, rightPose);
        }

        private bool ResolveHands(out Pose leftPose, out Pose rightPose)
        {
            leftPose = rightPose = default;
            if (_hands == null || !_hands.running)
            {
                SubsystemManager.GetSubsystems(_subsystems);
                _hands = _subsystems.Find(system => system.running);
            }
            return _hands != null && _hands.leftHand.isTracked && _hands.rightHand.isTracked &&
                _hands.leftHand.GetJoint(XRHandJointID.Wrist).TryGetPose(out leftPose) &&
                _hands.rightHand.GetJoint(XRHandJointID.Wrist).TryGetPose(out rightPose);
        }

        private void BindAnchors()
        {
            _left = new GameObject("LeftPerformanceWrist").transform;
            _left.SetParent(transform, false);
            _right = new GameObject("RightPerformanceWrist").transform;
            _right.SetParent(transform, false);
        }

        private void Apply(Transform anchor, Pose pose)
        {
            anchor.SetPositionAndRotation(_trackingSpace.TransformPoint(pose.position),
                _trackingSpace.rotation * pose.rotation);
        }
    }
}
