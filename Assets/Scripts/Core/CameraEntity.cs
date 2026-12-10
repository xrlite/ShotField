// CameraEntity：一台摄影机的完整身份。多实例并存 —— 这才是「多机位导演」的地基。
//
// 为什么不是给 Sp01ShotRig 加个 B 字段了事：
//   旧 A/B 是两套硬编码轨迹喂同一台相机，机位数被写死在代码里，加第三台就得改代码重编译。
//   实体化之后，机位是数据：想加几台就 new 几个，各自带 ID、参数、轨、Take，互不影响。
//
// 一台机由四样东西构成（缺一不可）：
//   ID      —— 稳定标识（CAM_A / CAM_B / CAM_01），Take 靠它挂回本机。
//   参数    —— 镜头（fov / 画幅 / 近远裁 / 35mm 等效焦距），决定「这是什么镜头」。
//   轨道    —— 位置轨 + 朝向轨两条独立曲线，决定「怎么动、看哪」。
//   Take    —— 拍下来的每一条，冻结保存，可重开。
//
// 手持：实体只记档位（Off/Light/Medium/Heavy），真正的阻尼与抖动在 HandheldRig 组件里做，
//       因为那是逐帧的视觉层，不该污染可序列化的镜头数据。

using System;
using System.Collections.Generic;
using UnityEngine;

namespace ShotField.Core
{
    /// <summary>手持档位。三档抖动 = Light / Medium / Heavy，Off 为不抖。</summary>
    public enum HandheldLevel { Off = 0, Light = 1, Medium = 2, Heavy = 3 }

    [Serializable]
    public class CameraEntity
    {
        public string id = "CAM_A";
        public string displayName = "A 机";

        [Tooltip("镜头参数：fov / 画幅 / 近远裁")]
        public ShotCameraState lens = new ShotCameraState();

        [Tooltip("位置轨：走位与景别推进")]
        public CameraPositionTrack position = new CameraPositionTrack();

        [Tooltip("朝向轨：注意力与摇向，与位置无关")]
        public CameraAimTrack aim = new CameraAimTrack();

        [Tooltip("这台机拍过的条目，按拍摄顺序")]
        public List<CameraTake> takes = new List<CameraTake>();

        public HandheldLevel handheld = HandheldLevel.Off;

        [Tooltip("手持阻尼时间（秒）。越大越「稳但迟钝」，0.1~0.3 接近真人肩扛")]
        public float handheldDamping = 0.18f;

        public int TakeCount => takes != null ? takes.Count : 0;
        public bool HasTrack => position != null && !position.IsEmpty;
        public float Duration => position != null ? position.duration : 0f;

        /// <summary>35mm 等效焦距（按画幅高 24mm 换算）。导演说「50 的镜头」比说 fov 直观。</summary>
        public float FocalLength35mm
        {
            get
            {
                float fov = lens != null ? lens.fieldOfView : 45f;
                float half = Mathf.Clamp(fov, 1f, 179f) * 0.5f * Mathf.Deg2Rad;
                return 12f / Mathf.Tan(half);
            }
            set
            {
                if (lens == null) lens = new ShotCameraState();
                float f = Mathf.Max(4f, value);
                lens.fieldOfView = 2f * Mathf.Atan(12f / f) * Mathf.Rad2Deg;
            }
        }

        /// <summary>单一求值入口：位置走位置轨，朝向走朝向轨，互不覆盖。</summary>
        public bool Evaluate(float t, bool hasSubject, Vector3 subjectPos,
                             out Vector3 pos, out Quaternion rot, out float fov)
        {
            pos = Vector3.zero;
            rot = Quaternion.identity;
            fov = lens != null ? lens.fieldOfView : 45f;
            if (!HasTrack) return false;

            pos = position.EvaluatePosition(t);
            fov = position.EvaluateFov(t);
            rot = aim != null
                ? aim.Evaluate(t, pos, position.EvaluateForward(t), hasSubject, subjectPos)
                : Quaternion.identity;
            return true;
        }

        /// <summary>拍一条：把当前位置轨与朝向轨冻结成 Take 挂到本机。
        /// 不重采样——位置轨上原有的 key 就是最保真的那一份。</summary>
        public CameraTake RecordTake(string takeId, string shotId, string note = "")
        {
            var take = new CameraTake
            {
                takeId = string.IsNullOrEmpty(takeId) ? NextTakeId() : takeId,
                cameraId = id,
                shotId = shotId ?? "",
                duration = Duration,
                recordedAt = Time.realtimeSinceStartup,
                note = note ?? "",
                position = position != null ? position.Clone() : new CameraPositionTrack(),
                aim = aim != null ? aim.Clone() : new CameraAimTrack(),
                lens = lens != null ? lens.Clone() : new ShotCameraState()
            };
            if (takes == null) takes = new List<CameraTake>();
            takes.Add(take);
            return take;
        }

        public string NextTakeId()
        {
            int n = (takes != null ? takes.Count : 0) + 1;
            return "Take_" + n.ToString("00");
        }

        public CameraTake LatestTake =>
            takes != null && takes.Count > 0 ? takes[takes.Count - 1] : null;

        public CameraTake TakeById(string takeId)
        {
            if (takes == null || string.IsNullOrEmpty(takeId)) return null;
            for (int i = takes.Count - 1; i >= 0; i--)
                if (takes[i] != null && takes[i].takeId == takeId) return takes[i];
            return null;
        }

        /// <summary>把一条 Take 的轨与参数装回本机（重开旧镜头）。</summary>
        public bool LoadTake(CameraTake take)
        {
            if (take == null || !take.IsValid) return false;
            position = take.position.Clone();
            aim = take.aim != null ? take.aim.Clone() : new CameraAimTrack();
            lens = take.lens != null ? take.lens.Clone() : lens;
            return true;
        }

        public CameraEntity Clone()
        {
            var c = new CameraEntity
            {
                id = id,
                displayName = displayName,
                lens = lens != null ? lens.Clone() : new ShotCameraState(),
                position = position != null ? position.Clone() : new CameraPositionTrack(),
                aim = aim != null ? aim.Clone() : new CameraAimTrack(),
                handheld = handheld,
                handheldDamping = handheldDamping
            };
            if (takes != null)
            {
                c.takes = new List<CameraTake>(takes.Count);
                for (int i = 0; i < takes.Count; i++)
                    if (takes[i] != null) c.takes.Add(takes[i].Clone());
            }
            return c;
        }
    }
}
