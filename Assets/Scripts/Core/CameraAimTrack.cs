// 朝向轨：只管「镜头看哪」，不管「镜头在哪」。
//
// 为什么必须和位置分开：
//   旧 CameraTrajectory 把 position / rotation 塞进同一个 TrajectoryPoint，于是「推轨」和「摇」被焊死——
//   想给一段推轨单独改朝向，就得重算整条位置曲线；想在两个机位之间只换注意力（改锁主体/改摇向），
//   位置也会被跟着重采样。分开之后，位置轨决定运镜，朝向轨决定注意力，两者各自可换、可单独 K 帧。
//
// 三种朝向来源：
//   Fixed        —— 定死一个朝向（或沿关键帧插值），适合固定机位、三脚架、死挂。
//   LookAtSubject —— 全程锁主体（aimHeight 抬到胸口，避免近机位切头）。
//   FollowPath   —— 朝位置轨的前进方向（轨道车、手持跟随），只吃位置轨导数，不吃 key。

using System;
using System.Collections.Generic;
using UnityEngine;

namespace ShotField.Core
{
    public enum CameraAimMode { Fixed = 0, LookAtSubject = 1, FollowPath = 2 }

    [Serializable]
    public struct AimKey
    {
        public float time;
        public Quaternion rotation;

        public AimKey(float time, Quaternion rotation)
        {
            this.time = time;
            this.rotation = rotation;
        }
    }

    [Serializable]
    public class CameraAimTrack
    {
        public CameraAimMode mode = CameraAimMode.Fixed;

        [Tooltip("Fixed 模式下的默认朝向；没有关键帧时直接用它")]
        public Quaternion fixedRotation = Quaternion.identity;

        [Tooltip("Fixed 模式下的朝向关键帧（可空）")]
        public List<AimKey> keys = new List<AimKey>();

        [Tooltip("锁主体时瞄的高度（世界米）。0 会瞄脚底，近机位切头")]
        public float aimHeight = 1.2f;

        [Tooltip("相机与目标贴得太近时不再重算朝向，避免除零抖动")]
        public float minDistance = 0.02f;

        /// <summary>
        /// 求某一时刻的朝向。
        /// pathForward 由调用方从位置轨算好再传进来——朝向轨不持有位置轨，保持单向依赖。
        /// </summary>
        public Quaternion Evaluate(float t, Vector3 camPos, Vector3 pathForward, bool hasSubject, Vector3 subjectPos)
        {
            switch (mode)
            {
                case CameraAimMode.LookAtSubject:
                    if (hasSubject)
                    {
                        var aim = subjectPos + Vector3.up * aimHeight;
                        var d = aim - camPos;
                        if (d.sqrMagnitude > minDistance * minDistance)
                            return Quaternion.LookRotation(d.normalized, Vector3.up);
                    }
                    break;

                case CameraAimMode.FollowPath:
                    if (pathForward.sqrMagnitude > 1e-6f)
                        return Quaternion.LookRotation(pathForward.normalized, Vector3.up);
                    break;
            }

            return EvaluateFixed(t);
        }

        public Quaternion EvaluateFixed(float t)
        {
            if (keys == null || keys.Count == 0) return fixedRotation;
            if (keys.Count == 1 || t <= keys[0].time) return keys[0].rotation;

            for (int i = 1; i < keys.Count; i++)
            {
                if (t > keys[i].time) continue;
                float span = keys[i].time - keys[i - 1].time;
                float a = span <= 1e-5f ? 1f : (t - keys[i - 1].time) / span;
                return Quaternion.Slerp(keys[i - 1].rotation, keys[i].rotation, a);
            }

            return keys[keys.Count - 1].rotation;
        }

        public void AddKey(float t, Quaternion rot)
        {
            keys.Add(new AimKey(t, rot));
            keys.Sort((a, b) => a.time.CompareTo(b.time));
        }

        public void ClearKeys() => keys.Clear();

        public CameraAimTrack Clone()
        {
            var c = new CameraAimTrack
            {
                mode = mode,
                fixedRotation = fixedRotation,
                aimHeight = aimHeight,
                minDistance = minDistance
            };
            if (keys != null) c.keys = new List<AimKey>(keys);
            return c;
        }

        /// <summary>拍一条 take 时把当前注意力方向冻结成朝向轨，之后回放不再依赖主体是否还在场。</summary>
        public static CameraAimTrack Frozen(Quaternion rotation) =>
            new CameraAimTrack { mode = CameraAimMode.Fixed, fixedRotation = rotation };
    }
}
