// 相机 Take：这台机「拍下来的这一条」冻结产物。
//
// 与 ActorTake 的分工（别混）：
//   ActorTake 记的是演员这条表演（谁走到哪、什么姿态），全组共用；
//   CameraTake 记的是某一台机对这一条表演的取景（这台机在哪、看哪、多大视角）。
//   同一段表演、三台机，就是三条 CameraTake 对一条 ActorTake——这才是「多机位」的本体。
//
// 为什么 Take 要冻结成独立轨而不是引用 CameraEntity：
//   实体会继续被改（推近一格、换锁主体），Take 必须保持拍摄当时的样子，否则「重开旧镜头」会跟着变。
//   冻结之后 Take 自带完整求值数据，回放不依赖实体当前状态，也不依赖主体是否还在场。

using System;
using UnityEngine;

namespace ShotField.Core
{
    [Serializable]
    public class CameraTake
    {
        public string takeId = "Take_01";
        public string cameraId = "";
        public string shotId = "";
        public float duration;
        public float recordedAt;

        public CameraPositionTrack position = new CameraPositionTrack();
        public CameraAimTrack aim = new CameraAimTrack();
        public ShotCameraState lens = new ShotCameraState();

        [TextArea(2, 4)]
        public string note = "";

        public bool IsValid => position != null && !position.IsEmpty;

        public int Count => position != null ? position.Count : 0;

        /// <summary>回放求值：位置与朝向各自走自己的轨，互不覆盖。</summary>
        public bool Sample(float t, bool hasSubject, Vector3 subjectPos,
                           out Vector3 pos, out Quaternion rot, out float fov)
        {
            pos = Vector3.zero;
            rot = Quaternion.identity;
            fov = 45f;
            if (!IsValid) return false;

            pos = position.EvaluatePosition(t);
            fov = position.EvaluateFov(t);
            rot = aim != null
                ? aim.Evaluate(t, pos, position.EvaluateForward(t), hasSubject, subjectPos)
                : Quaternion.identity;
            return true;
        }

        public CameraTake Clone()
        {
            var c = new CameraTake
            {
                takeId = takeId,
                cameraId = cameraId,
                shotId = shotId,
                duration = duration,
                recordedAt = recordedAt,
                note = note,
                position = position != null ? position.Clone() : new CameraPositionTrack(),
                aim = aim != null ? aim.Clone() : new CameraAimTrack(),
                lens = lens != null ? lens.Clone() : new ShotCameraState()
            };
            return c;
        }

        /// <summary>把 Take 的镜头参数套回一台实体相机（回放旧镜头时用）。</summary>
        public void ApplyLens(UnityEngine.Camera cam)
        {
            if (cam == null || lens == null) return;
            cam.fieldOfView = lens.fieldOfView;
            cam.aspect = ShotCameraState.NormalizeAspect(lens.aspect);
            cam.nearClipPlane = lens.nearClip;
            cam.farClipPlane = lens.farClip;
        }
    }
}
