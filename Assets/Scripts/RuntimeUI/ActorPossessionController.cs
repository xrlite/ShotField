using System;
using ShotField.Core;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 1:1 演员附身录制控制器：接替场景角色、根据用户眼高标定身高比例、
    /// 采集 30Hz 头手位姿录制为 ActorPerformanceClip，并支持退出附身后即时还原复拍。
    /// </summary>
    public class ActorPossessionController : MonoBehaviour
    {
        public enum State { Idle, Rehearsing, Recording, Replaying }

        [Header("状态")]
        public State currentState = State.Idle;
        public GameObject possessedActor;
        public float scaleRatio = 1.0f;

        [Header("硬件/虚拟输入源")]
        public Transform headAnchor;
        public Transform leftHandAnchor;
        public Transform rightHandAnchor;

        [Header("当前片段")]
        public ActorPerformanceClip activeClip;

        private HumanoidThreePointIkDriver _ikDriver;
        private float _recordTimer = 0f;
        private float _playbackTimer = 0f;
        private const float SampleInterval = 1f / 30f;
        private ActorPerformanceClip _clipBeforeRecording;

        public bool IsRecording => currentState == State.Recording;
        public bool IsPossessing => possessedActor != null && currentState != State.Idle;

        internal static ActorPossessionController FindOrCreate()
        {
            var controller = FindAnyObjectByType<ActorPossessionController>();
            return controller != null
                ? controller
                : new GameObject("[ActorPossessionController]").AddComponent<ActorPossessionController>();
        }

        public void Possess(GameObject actor, Transform head, Transform leftHand, Transform rightHand)
        {
            if (actor == null) return;
            possessedActor = actor;
            headAnchor = head;
            leftHandAnchor = leftHand;
            rightHandAnchor = rightHand;

            if (_ikDriver != null) _ikDriver.ikActive = false;
            _ikDriver = HumanoidThreePointIkDriver.ForActor(actor.transform);
            float actorEyeH = 1.6f;
            var anim = _ikDriver != null ? _ikDriver.Animator : null;
            if (anim != null && anim.isHuman)
            {
                var eyeBone = anim.GetBoneTransform(HumanBodyBones.Head);
                if (eyeBone != null) actorEyeH = eyeBone.position.y - actor.transform.position.y;
            }
            scaleRatio = Mathf.Clamp((head != null ? head.position.y : 1.6f) / Mathf.Max(0.5f, actorEyeH), 0.7f, 1.4f);
            currentState = State.Rehearsing;
        }

        public void StartRecording(string clipId = "Perf_01")
        {
            if (possessedActor == null || IsRecording) return;
            _clipBeforeRecording = activeClip;
            var marker = possessedActor.GetComponent<SemanticMarker>();
            string actorId = marker != null && !string.IsNullOrEmpty(marker.markerId) ? marker.markerId : possessedActor.name;
            activeClip = new ActorPerformanceClip { clipId = clipId, actorId = actorId, scaleRatio = scaleRatio };
            _recordTimer = 0f;
            activeClip.AddFrame(ReadTrackedFrame(0f));
            currentState = State.Recording;
            FindAnyObjectByType<ThreeCardWorkspace>()?.SetRecordingFocus(true);
        }

        public void StopRecording()
        {
            if (currentState != State.Recording) return;
            if (activeClip != null && activeClip.duration < _recordTimer)
                activeClip.AddFrame(ReadTrackedFrame(_recordTimer));
            currentState = State.Idle;
            _clipBeforeRecording = null;
            FindAnyObjectByType<ThreeCardWorkspace>()?.SetRecordingFocus(false);
            if (activeClip != null)
            {
                if (activeClip.Count < 2 || !HasMeaningfulMotion(activeClip))
                    Debug.Log("[Possession] static-hold detected (no motion delta)");
                if (activeClip.Count >= 2)
                    ActorTakePlayer.PublishRecordedTake(activeClip.ToActorTake());
            }
        }

        public static bool HasMeaningfulMotion(ActorPerformanceClip clip, float minPosDelta = 0.005f, float minAngleDeg = 1.0f)
        {
            if (clip == null || clip.Count < 2) return false;
            var a = clip.frames[0];
            float posSq = minPosDelta * minPosDelta;
            for (int i = 1; i < clip.Count; i++)
            {
                var b = clip.frames[i];
                if (Moved(a.rootPosition, a.rootRotation, b.rootPosition, b.rootRotation, posSq, minAngleDeg) ||
                    Moved(a.headPosition, a.headRotation, b.headPosition, b.headRotation, posSq, minAngleDeg) ||
                    Moved(a.leftHandPosition, a.leftHandRotation, b.leftHandPosition, b.leftHandRotation, posSq, minAngleDeg) ||
                    Moved(a.rightHandPosition, a.rightHandRotation, b.rightHandPosition, b.rightHandRotation, posSq, minAngleDeg))
                    return true;
            }
            return false;
        }

        private static bool Moved(Vector3 p0, Quaternion r0, Vector3 p1, Quaternion r1, float posSq, float deg) =>
            (p1 - p0).sqrMagnitude >= posSq || Quaternion.Angle(r0, r1) >= deg;

        public void FinishRecording(bool keep)
        {
            if (!IsRecording) return;
            if (keep) { StopRecording(); StartReplay(activeClip); return; }
            var previous = _clipBeforeRecording;
            activeClip = null;
            StopRecording();
            activeClip = previous;
            Unpossess();
        }

        public void StartReplay(ActorPerformanceClip clip)
        {
            if (possessedActor == null || clip == null || clip.Count == 0) return;
            activeClip = clip;
            _playbackTimer = 0f;
            currentState = State.Replaying;
        }

        public void Unpossess()
        {
            if (IsRecording) { FinishRecording(false); return; }
            if (_ikDriver != null) _ikDriver.ikActive = false;
            possessedActor = null;
            currentState = State.Idle;
        }

        internal static Transform FindTrackedHand(string objectName) =>
            UnityEngine.XR.XRSettings.isDeviceActive ? GameObject.Find(objectName)?.transform : null;

        private PerformancePoseFrame ReadTrackedFrame(float time)
        {
            var root = possessedActor.transform;
            var targets = PerformanceTargets.None;
            if (headAnchor != null) targets |= PerformanceTargets.Head;
            if (leftHandAnchor != null) targets |= PerformanceTargets.LeftHand;
            if (rightHandAnchor != null) targets |= PerformanceTargets.RightHand;
            return new PerformancePoseFrame
            {
                time = time, rootPosition = root.position, rootRotation = root.rotation,
                hasExplicitTargets = true, trackedTargets = targets,
                headPosition = headAnchor != null ? headAnchor.position : Vector3.zero,
                headRotation = headAnchor != null ? headAnchor.rotation : Quaternion.identity,
                leftHandPosition = leftHandAnchor != null ? leftHandAnchor.position : Vector3.zero,
                leftHandRotation = leftHandAnchor != null ? leftHandAnchor.rotation : Quaternion.identity,
                rightHandPosition = rightHandAnchor != null ? rightHandAnchor.position : Vector3.zero,
                rightHandRotation = rightHandAnchor != null ? rightHandAnchor.rotation : Quaternion.identity
            };
        }

        private void Update()
        {
            if (possessedActor == null) return;
            if (currentState == State.Rehearsing || currentState == State.Recording)
            {
                if (currentState == State.Recording) _recordTimer += Time.deltaTime;
                var frame = ReadTrackedFrame(_recordTimer);
                if (_ikDriver != null) _ikDriver.ApplyGoals(frame);
                if (currentState == State.Recording && activeClip != null && _recordTimer - activeClip.duration >= SampleInterval)
                    activeClip.AddFrame(frame);
                return;
            }
            if (currentState == State.Replaying && activeClip != null)
            {
                _playbackTimer = Mathf.Min(activeClip.duration, _playbackTimer + Time.deltaTime);
                var frame = activeClip.Evaluate(_playbackTimer);
                if (_ikDriver != null) _ikDriver.ApplyFrame(frame);
                else possessedActor.transform.SetPositionAndRotation(frame.rootPosition, frame.rootRotation);
                if (_playbackTimer >= activeClip.duration)
                {
                    if (_ikDriver != null) _ikDriver.ikActive = false;
                    currentState = State.Idle;
                }
            }
        }
    }
}
