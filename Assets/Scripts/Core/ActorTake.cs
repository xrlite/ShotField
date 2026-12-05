using System;
using System.Collections.Generic;
using UnityEngine;

namespace ShotField.Core
{
    [Serializable]
    public struct ActorKeyframe
    {
        public float time;
        public Vector3 position;
        public Quaternion rotation;
        public string actionTag;

        public ActorKeyframe(float time, Vector3 pos, Quaternion rot, string action = "")
        {
            this.time = time;
            this.position = pos;
            this.rotation = rot;
            this.actionTag = action ?? "";
        }

        public static ActorKeyframe Lerp(ActorKeyframe a, ActorKeyframe b, float t) =>
            new ActorKeyframe(
                Mathf.Lerp(a.time, b.time, t),
                Vector3.Lerp(a.position, b.position, t),
                Quaternion.Slerp(a.rotation, b.rotation, t),
                t < 0.5f ? a.actionTag : b.actionTag);
    }

    [Serializable]
    public struct ActorKeyframeDto
    {
        public float t;
        public float px, py, pz;
        public float rx, ry, rz, rw;
        public string action;

        public ActorKeyframeDto(ActorKeyframe k)
        {
            t = k.time;
            px = k.position.x; py = k.position.y; pz = k.position.z;
            rx = k.rotation.x; ry = k.rotation.y; rz = k.rotation.z; rw = k.rotation.w;
            action = k.actionTag;
        }

        public ActorKeyframe ToKeyframe() =>
            new ActorKeyframe(t, new Vector3(px, py, pz), new Quaternion(rx, ry, rz, rw), action);
    }

    [Serializable]
    public class ActorTakeDto
    {
        public string takeId;
        public string actorId;
        public float duration;
        public List<ActorKeyframeDto> keyframes = new List<ActorKeyframeDto>();
        public List<PerformancePoseFrame> performanceFrames;
    }

    [Serializable]
    public class ActorTake
    {
        public string takeId = "Take_01";
        public string actorId = "actorA";
        public float duration = 0f;
        public List<ActorKeyframe> keyframes = new List<ActorKeyframe>();
        public List<PerformancePoseFrame> performanceFrames;

        public int Count => keyframes.Count;

        public void AddKeyframe(float t, Vector3 pos, Quaternion rot, string action = "")
        {
            keyframes.Add(new ActorKeyframe(t, pos, rot, action));
            if (t > duration) duration = t;
        }

        public ActorKeyframe Evaluate(float t)
        {
            if (keyframes == null || keyframes.Count == 0)
                return new ActorKeyframe(0f, Vector3.zero, Quaternion.identity);
            if (t >= duration) return keyframes[keyframes.Count - 1];
            KeyframeTrack.FindSegment(keyframes, k => k.time, t, out int idxA, out int idxB, out float alpha);
            if (idxA < 0) return new ActorKeyframe(0f, Vector3.zero, Quaternion.identity);
            return idxA == idxB ? keyframes[idxA] : ActorKeyframe.Lerp(keyframes[idxA], keyframes[idxB], alpha);
        }

        public bool TrySamplePose(float time, out PerformancePoseFrame frame)
        {
            frame = default;
            if (performanceFrames == null || performanceFrames.Count == 0) return false;
            frame = ActorPerformanceClip.EvaluateFrames(performanceFrames, time);
            return true;
        }

        public ActorTake SliceFrom(float start)
        {
            start = Mathf.Clamp(start, 0f, duration);
            var take = new ActorTake { takeId = takeId, actorId = actorId, duration = duration - start };
            var first = Evaluate(start);
            take.AddKeyframe(0f, first.position, first.rotation, first.actionTag);
            foreach (var key in keyframes)
                if (key.time > start)
                    take.AddKeyframe(key.time - start, key.position, key.rotation, key.actionTag);

            if (TrySamplePose(start, out var firstPose))
            {
                firstPose.time = 0f;
                take.performanceFrames = new List<PerformancePoseFrame> { firstPose };
                foreach (var sample in performanceFrames)
                {
                    if (sample.time <= start) continue;
                    var shifted = sample;
                    shifted.time -= start;
                    take.performanceFrames.Add(shifted);
                }
            }
            return take;
        }

        public ActorTakeDto ToDto()
        {
            if (keyframes == null || keyframes.Count == 0) return null;
            var dto = new ActorTakeDto { takeId = takeId, actorId = actorId, duration = duration };
            for (int i = 0; i < keyframes.Count; i++) dto.keyframes.Add(new ActorKeyframeDto(keyframes[i]));
            dto.performanceFrames = CopyPerformanceFrames(performanceFrames);
            return dto;
        }

        public static ActorTake FromDto(ActorTakeDto dto)
        {
            if (dto == null || dto.keyframes == null || dto.keyframes.Count == 0) return null;
            var take = new ActorTake { takeId = dto.takeId, actorId = dto.actorId, duration = dto.duration };
            for (int i = 0; i < dto.keyframes.Count; i++) take.keyframes.Add(dto.keyframes[i].ToKeyframe());
            take.performanceFrames = CopyPerformanceFrames(dto.performanceFrames);
            return take;
        }

        public ActorTake Clone()
        {
            var clone = new ActorTake { takeId = takeId, actorId = actorId, duration = duration };
            if (keyframes != null) clone.keyframes = new List<ActorKeyframe>(keyframes);
            clone.performanceFrames = CopyPerformanceFrames(performanceFrames);
            return clone;
        }

        private static List<PerformancePoseFrame> CopyPerformanceFrames(List<PerformancePoseFrame> frames) =>
            frames == null || frames.Count == 0 ? null : new List<PerformancePoseFrame>(frames);
    }
}
