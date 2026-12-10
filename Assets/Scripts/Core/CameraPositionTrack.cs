// 位置轨：只管「镜头在哪 + 多大视角」，朝向交给 CameraAimTrack。
//
// 为什么 fov 跟位置放在一起而不是跟朝向：
//   推轨（dolly）与变焦（zoom）在导演语言里都算「景别推进」，是同一条节奏；摇和俯仰算「注意力」。
//   旧结构把 位置+朝向+fov 三样捆在一个点里，导致「只改景别不动走位」这种最基本的要求做不到。
//
// 与旧 CameraTrajectory 的关系：
//   能双向转换。FromTrajectory 丢弃旋转（旧数据里的旋转是位置轨顺带算的，不算真朝向）；
//   ToTrajectory 需要外部先给朝向轨，用来喂还只认 CameraTrajectory 的老管线（监视器、参考包）。

using System;
using System.Collections.Generic;
using UnityEngine;

namespace ShotField.Core
{
    [Serializable]
    public struct PositionKey
    {
        public float time;
        public Vector3 position;
        public float fieldOfView;

        public PositionKey(float time, Vector3 position, float fieldOfView)
        {
            this.time = time;
            this.position = position;
            this.fieldOfView = fieldOfView;
        }

        public static PositionKey Lerp(PositionKey a, PositionKey b, float t) =>
            new PositionKey(
                Mathf.Lerp(a.time, b.time, t),
                Vector3.Lerp(a.position, b.position, t),
                Mathf.Lerp(a.fieldOfView, b.fieldOfView, t));
    }

    [Serializable]
    public class CameraPositionTrack
    {
        public List<PositionKey> keys = new List<PositionKey>();
        public float duration;

        public int Count => keys.Count;
        public bool IsEmpty => keys == null || keys.Count == 0;

        public void AddKey(float t, Vector3 pos, float fov = 45f)
        {
            if (keys.Count > 0 && t <= keys[keys.Count - 1].time)
                t = keys[keys.Count - 1].time + 0.001f;
            keys.Add(new PositionKey(t, pos, fov));
            if (t > duration) duration = t;
        }

        public void Clear() { keys.Clear(); duration = 0f; }

        public Vector3 EvaluatePosition(float t)
        {
            if (IsEmpty) return Vector3.zero;
            if (keys.Count == 1 || t <= keys[0].time) return keys[0].position;
            if (t >= duration) return keys[keys.Count - 1].position;

            int i = FindSegment(t);
            var a = keys[i];
            var b = keys[i + 1];
            float span = b.time - a.time;
            float alpha = span <= 1e-5f ? 1f : Mathf.Clamp01((t - a.time) / span);
            return Vector3.Lerp(a.position, b.position, alpha);
        }

        public float EvaluateFov(float t)
        {
            if (IsEmpty) return 45f;
            if (keys.Count == 1 || t <= keys[0].time) return keys[0].fieldOfView;
            if (t >= duration) return keys[keys.Count - 1].fieldOfView;

            int i = FindSegment(t);
            var a = keys[i];
            var b = keys[i + 1];
            float span = b.time - a.time;
            float alpha = span <= 1e-5f ? 1f : Mathf.Clamp01((t - a.time) / span);
            return Mathf.Lerp(a.fieldOfView, b.fieldOfView, alpha);
        }

        /// <summary>沿轨前进方向（供 FollowPath 朝向用）。端点处取邻段的方向，不会退化。</summary>
        public Vector3 EvaluateForward(float t)
        {
            if (IsEmpty || keys.Count < 2) return Vector3.zero;
            const float h = 0.02f;
            float t0 = Mathf.Max(0f, t - h);
            float t1 = Mathf.Min(duration, t + h);
            if (t1 - t0 < 1e-4f) return Vector3.zero;
            return EvaluatePosition(t1) - EvaluatePosition(t0);
        }

        public PositionKey Evaluate(float t) =>
            new PositionKey(t, EvaluatePosition(t), EvaluateFov(t));

        int FindSegment(float t)
        {
            int lo = 0, hi = keys.Count - 1;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) >> 1;
                if (keys[mid].time <= t) lo = mid; else hi = mid;
            }
            return lo;
        }

        /// <summary>从旧轨迹转过来，丢掉旋转。旧旋转是按位置差分算的，不是导演意图。</summary>
        public static CameraPositionTrack FromTrajectory(CameraTrajectory traj)
        {
            var track = new CameraPositionTrack();
            if (traj == null || traj.points == null) return track;
            for (int i = 0; i < traj.points.Count; i++)
            {
                var p = traj.points[i];
                track.keys.Add(new PositionKey(p.time, p.position, p.fieldOfView));
            }
            track.duration = traj.totalDuration;
            return track;
        }

        /// <summary>反向兼容：位置来自本轨，朝向来自 aim 轨，拼成老管线认识的 CameraTrajectory。</summary>
        public CameraTrajectory ToTrajectory(CameraAimTrack aim, bool hasSubject, Vector3 subjectPos)
        {
            var traj = new CameraTrajectory { totalDuration = duration };
            if (IsEmpty) return traj;
            for (int i = 0; i < keys.Count; i++)
            {
                var k = keys[i];
                var rot = aim != null
                    ? aim.Evaluate(k.time, k.position, EvaluateForward(k.time), hasSubject, subjectPos)
                    : Quaternion.identity;
                traj.AddPoint(k.time, k.position, rot, k.fieldOfView);
            }
            return traj;
        }

        public CameraPositionTrack Clone()
        {
            var c = new CameraPositionTrack { duration = duration };
            if (keys != null) c.keys = new List<PositionKey>(keys);
            return c;
        }

        public CameraPositionTrack Reversed()
        {
            var c = new CameraPositionTrack();
            if (IsEmpty) return c;
            for (int i = keys.Count - 1; i >= 0; i--)
                c.AddKey(duration - keys[i].time, keys[i].position, keys[i].fieldOfView);
            return c;
        }
    }
}
