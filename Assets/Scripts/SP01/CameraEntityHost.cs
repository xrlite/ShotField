// CameraEntityHost：把 CameraEntity（纯数据）接到一台 Unity Camera 上，并管理多台。
//
// 分工：
//   CameraEntity 只描述「这台机是什么、怎么动、拍过什么」，不碰场景对象；
//   本组件负责求值、落位、喂手持基准、切机位、拍 take。换场景/换相机不用动数据。
//
// 尺度口径（沿用 Sp01ShotRig 的已修正版本，勿改回世界坐标）：
//   轨里的坐标是「沙盘基准世界坐标」，落位时除以 baseScale 转成相机本地坐标，
//   于是 Stage 在 1.25 与 3.8 之间切换时机位等比跟随，两种尺度取景一致。
//   朝向必须用「换算后的真实世界位置」算，不能用基准坐标——Stage 放大后两者不同。
//
// 多实例：cameras 是数据列表，Cut 只换 activeId，不销毁不重建，加机位即加元素。

using System.Collections.Generic;
using ShotField.Core;
using UnityEngine;

namespace ShotField.SP01
{
    [DefaultExecutionOrder(80)]
    [DisallowMultipleComponent]
    public sealed partial class CameraEntityHost : MonoBehaviour
    {
        [Tooltip("影视相机；留空则用本物体上的 Camera")]
        public UnityEngine.Camera filmCamera;

        [Tooltip("手持层；留空则找同物体 HandheldRig")]
        public HandheldRig rig;

        [Tooltip("锁主体朝向的目标（演员根节点）")]
        public Transform lookTarget;

        [Tooltip("沙盘态 Stage 缩放，轨迹坐标的基准")]
        public float baseScale = Sp01ShotRig.BaseScale;

        [Header("机位列表（可多台）")]
        public List<CameraEntity> cameras = new List<CameraEntity>();
        public string activeId = "CAM_A";

        [Header("播放")]
        [Tooltip("开启后按 autoSpeed 自动推进当前机位的 t，方便直接看运镜")]
        public bool autoAdvance;
        public float autoSpeed = 1f;
        public float currentTime;

        public CameraEntity Active => Find(activeId);
        public bool HasSubject => lookTarget != null;
        public Vector3 SubjectPos => lookTarget != null ? lookTarget.position : Vector3.zero;

        void Awake()
        {
            if (filmCamera == null) filmCamera = GetComponent<UnityEngine.Camera>();
            if (rig == null) rig = GetComponent<HandheldRig>();
            if (cameras.Count == 0) cameras.Add(DefaultA());
            if (string.IsNullOrEmpty(activeId)) activeId = cameras[0].id;
        }

        void LateUpdate()
        {
            if (!autoAdvance) return;
            var e = Active;
            if (e == null || e.Duration <= 0f) return;
            currentTime += Time.unscaledDeltaTime * autoSpeed;
            if (currentTime > e.Duration) currentTime = 0f;
            Apply(e, currentTime, snap: false);
        }

        // ── 机位管理 ────────────────────────────────────────────

        public CameraEntity Find(string id)
        {
            if (cameras == null || string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < cameras.Count; i++)
                if (cameras[i] != null && cameras[i].id == id) return cameras[i];
            return null;
        }

        /// <summary>新增一台机。ID 重复则直接返回已有的那台，避免同一机位两份数据。</summary>
        public CameraEntity Register(string id, string displayName)
        {
            var existing = Find(id);
            if (existing != null) return existing;

            var e = new CameraEntity { id = id, displayName = string.IsNullOrEmpty(displayName) ? id : displayName };
            cameras.Add(e);
            return e;
        }

        public bool Remove(string id)
        {
            var e = Find(id);
            if (e == null) return false;
            cameras.Remove(e);
            if (activeId == id && cameras.Count > 0) activeId = cameras[0].id;
            return true;
        }

        /// <summary>切机位并落到该机 t 时刻。snap=true 时跳手持阻尼，避免切镜时滑过去。</summary>
        public bool Cut(string id, float t = 0f, bool snap = true)
        {
            var e = Find(id);
            if (e == null || !e.HasTrack) return false;

            activeId = id;
            currentTime = Mathf.Clamp(t, 0f, e.Duration);
            Apply(e, currentTime, snap);
            Debug.Log($"[CE] cut {id} t={currentTime:F2} takes={e.TakeCount}");
            return true;
        }

        /// <summary>按归一化进度 0..1 推当前机位。</summary>
        public bool Seek(float normalized)
        {
            var e = Active;
            if (e == null || !e.HasTrack) return false;
            currentTime = Mathf.Clamp01(normalized) * e.Duration;
            Apply(e, currentTime, snap: false);
            return true;
        }

        // ── Take ────────────────────────────────────────────────

        public CameraTake Record(string id, string shotId, string note = "")
        {
            var e = Find(id);
            if (e == null || !e.HasTrack) return null;
            var take = e.RecordTake(null, shotId, note);
            Debug.Log($"[CE] take {e.id}/{take.takeId} shot={shotId} keys={take.Count} dur={take.duration:F2}");
            return take;
        }

        public bool LoadTake(string id, string takeId, bool cutToIt = true)
        {
            var e = Find(id);
            if (e == null) return false;
            var take = e.TakeById(takeId);
            if (take == null || !e.LoadTake(take)) return false;
            if (cutToIt) Cut(id, 0f);
            return true;
        }

        // ── 求值与落位 ──────────────────────────────────────────

        void Apply(CameraEntity e, float t, bool snap)
        {
            if (filmCamera == null || e == null || !e.HasTrack) return;

            var track = e.position;
            Vector3 posBase = track.EvaluatePosition(t);
            float fov = track.EvaluateFov(t);

            var camT = filmCamera.transform;
            var stage = camT.parent;
            Vector3 local = posBase / Mathf.Max(0.0001f, baseScale);
            camT.localPosition = local;

            // 真实世界位置：Stage 缩放后与基准坐标不同，朝向必须用这个算。
            Vector3 world = stage != null ? stage.TransformPoint(local) : local;

            // 前进方向只取方向，长度无关，所以不做尺度换算。
            Vector3 fwdBase = track.EvaluateForward(t);
            Vector3 fwdWorld = stage != null ? stage.TransformDirection(fwdBase) : fwdBase;

            Quaternion rot = e.aim != null
                ? e.aim.Evaluate(t, world, fwdWorld, HasSubject, SubjectPos)
                : Quaternion.identity;

            filmCamera.fieldOfView = fov;
            if (e.lens != null)
            {
                filmCamera.aspect = ShotCameraState.NormalizeAspect(e.lens.aspect);
                filmCamera.nearClipPlane = e.lens.nearClip;
                filmCamera.farClipPlane = e.lens.farClip;
            }

            if (rig != null)
            {
                rig.level = e.handheld;
                rig.damping = e.handheldDamping;
                if (snap) rig.Snap(world, rot);
                else rig.SetBase(world, rot);
            }
            else
            {
                camT.SetPositionAndRotation(world, rot);
            }
        }
    }
}
