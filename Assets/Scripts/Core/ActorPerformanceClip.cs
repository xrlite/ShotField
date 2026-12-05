using System;
using System.Collections.Generic;
using UnityEngine;

namespace ShotField.Core
{
    [Flags]
    public enum PerformanceTargets { None = 0, Head = 1, LeftHand = 2, RightHand = 4, All = 7 }

    /// <summary>
    /// 3 点 VR 关键帧（Root + 头部 + 左右手局部相对位姿）。
    /// </summary>
    [Serializable]
    public struct PerformancePoseFrame
    {
        public float time;
        public Vector3 rootPosition;
        public Quaternion rootRotation;
        public Vector3 headPosition;
        public Quaternion headRotation;
        public Vector3 leftHandPosition;
        public Quaternion leftHandRotation;
        public Vector3 rightHandPosition;
        public Quaternion rightHandRotation;
        public PerformanceTargets trackedTargets;
        public bool hasExplicitTargets;

        public PerformanceTargets Targets => hasExplicitTargets ? trackedTargets : PerformanceTargets.All;

        public static PerformancePoseFrame Lerp(PerformancePoseFrame a, PerformancePoseFrame b, float t)
        {
            var nearest = t < 0.5f ? a : b;
            bool blendGoals = a.Targets == b.Targets;
            return new PerformancePoseFrame
            {
                time = Mathf.Lerp(a.time, b.time, t),
                rootPosition = Vector3.Lerp(a.rootPosition, b.rootPosition, t),
                rootRotation = Quaternion.Slerp(a.rootRotation, b.rootRotation, t),
                trackedTargets = nearest.trackedTargets,
                hasExplicitTargets = nearest.hasExplicitTargets,
                headPosition = blendGoals ? Vector3.Lerp(a.headPosition, b.headPosition, t) : nearest.headPosition,
                headRotation = blendGoals ? Quaternion.Slerp(a.headRotation, b.headRotation, t) : nearest.headRotation,
                leftHandPosition = blendGoals ? Vector3.Lerp(a.leftHandPosition, b.leftHandPosition, t) : nearest.leftHandPosition,
                leftHandRotation = blendGoals ? Quaternion.Slerp(a.leftHandRotation, b.leftHandRotation, t) : nearest.leftHandRotation,
                rightHandPosition = blendGoals ? Vector3.Lerp(a.rightHandPosition, b.rightHandPosition, t) : nearest.rightHandPosition,
                rightHandRotation = blendGoals ? Quaternion.Slerp(a.rightHandRotation, b.rightHandRotation, t) : nearest.rightHandRotation
            };
        }
    }

    [Serializable]
    public class ActorPerformanceClipDto
    {
        public string clipId;
        public string actorId;
        public float duration;
        public float scaleRatio;
        public List<PerformancePoseFrame> frames = new List<PerformancePoseFrame>();
    }

    /// <summary>
    /// 1:1 真人表演实录数据载体：存储 30Hz 骨骼与肢体动作采样。
    /// 向后兼容现有 ActorTake，支持多机位复拍与回放。
    /// </summary>
    [Serializable]
    public class ActorPerformanceClip
    {
        public string clipId = "Perf_01";
        public string actorId = "actorA";
        public float duration = 0f;
        public float scaleRatio = 1.0f;
        public List<PerformancePoseFrame> frames = new List<PerformancePoseFrame>();

        public int Count => frames.Count;

        public void AddFrame(float t, Vector3 rootPos, Quaternion rootRot,
            Vector3 headPos, Quaternion headRot,
            Vector3 lHandPos, Quaternion lHandRot,
            Vector3 rHandPos, Quaternion rHandRot)
        {
            frames.Add(new PerformancePoseFrame
            {
                time = t,
                rootPosition = rootPos, rootRotation = rootRot,
                headPosition = headPos, headRotation = headRot,
                leftHandPosition = lHandPos, leftHandRotation = lHandRot,
                rightHandPosition = rHandPos, rightHandRotation = rHandRot
            });
            if (t > duration) duration = t;
        }

        public PerformancePoseFrame Evaluate(float t) => EvaluateFrames(frames, t);

        internal static PerformancePoseFrame EvaluateFrames(List<PerformancePoseFrame> samples, float t)
        {
            if (samples == null || samples.Count == 0) return default;
            KeyframeTrack.FindSegment(samples, f => f.time, t, out int idxA, out int idxB, out float alpha);
            if (idxA < 0) return samples[0];
            return idxA == idxB ? samples[idxA] : PerformancePoseFrame.Lerp(samples[idxA], samples[idxB], alpha);
        }

        public void AddFrame(PerformancePoseFrame frame)
        {
            frames.Add(frame);
            duration = Mathf.Max(duration, frame.time);
        }

        public ActorTake ToActorTake()
        {
            var take = new ActorTake { takeId = clipId, actorId = actorId, duration = duration };
            if (frames.Count > 0) take.performanceFrames = new List<PerformancePoseFrame>(frames);
            for (int i = 0; i < frames.Count; i++)
            {
                var f = frames[i];
                take.AddKeyframe(f.time, f.rootPosition, f.rootRotation, "performance");
            }
            return take;
        }

        public string ToJson()
        {
            var dto = new ActorPerformanceClipDto
            {
                clipId = clipId, actorId = actorId, duration = duration,
                scaleRatio = scaleRatio, frames = new List<PerformancePoseFrame>(frames)
            };
            return JsonUtility.ToJson(dto);
        }

        public static ActorPerformanceClip FromJson(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            var dto = JsonUtility.FromJson<ActorPerformanceClipDto>(json);
            if (dto == null) return null;
            return new ActorPerformanceClip
            {
                clipId = dto.clipId, actorId = dto.actorId,
                duration = dto.duration, scaleRatio = dto.scaleRatio,
                frames = dto.frames ?? new List<PerformancePoseFrame>()
            };
        }
    }
}
