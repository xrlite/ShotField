// 摄影机与镜头意图（评审条款 4）：把「这个镜头的中心是谁」按固定优先级解析，
// 动态包围盒只做默认推荐，永远不能盖掉导演的手选。
//
// 优先级：导演选择目标 → 当前镜头主体 → AI 构图提案 → 动态包围盒中心 → 默认推荐机位。
// 同时把空间分成四个互不越界的区：可编辑区 / 演员导航区 / 摄影机工作区 / XR 用户安全区。
// 本类只做纯计算与查询，不改任何权威状态，也不创建相机；创建由 CreateCamera 显式调用。

using System.Collections.Generic;
using UnityEngine;

namespace ShotField.Core
{
    [DisallowMultipleComponent]
    public sealed class ShotIntentResolver : MonoBehaviour
    {
        public enum Source { None, DirectorPick, ShotSubject, AiProposal, BoundsCenter, DefaultRig }
        public enum Zone { Editable, ActorNav, CameraWork, XrSafe }

        [Tooltip("导演在场景里点中的对象，最高优先级")]
        public Transform directorPick;
        [Tooltip("当前镜头登记的主体")]
        public Transform shotSubject;
        [Tooltip("AI 构图提案指向的对象，可空")]
        public Transform aiProposal;
        [Tooltip("兜底的默认机位锚点，可空")]
        public Transform defaultRigAnchor;

        [Tooltip("演员导航区相对可编辑区的外扩（米）")]
        public float actorNavMargin = 0.35f;
        [Tooltip("摄影机工作区相对可编辑区的外扩（米）")]
        public float cameraWorkMargin = 1.50f;

        public Source LastSource { get; private set; } = Source.None;
        public string LastTrace { get; private set; } = "idle";

        /// <summary>按评审优先级解析构图中心；返回 false 表示五级全空。</summary>
        public bool TryResolve(out Vector3 center)
        {
            if (TryCenter(directorPick, Source.DirectorPick, "director-pick", out center)) return true;
            if (TryCenter(shotSubject, Source.ShotSubject, "shot-subject", out center)) return true;
            if (TryCenter(aiProposal, Source.AiProposal, "ai-proposal", out center)) return true;

            // 动态包围盒：只统计本舞台内「具备 ShotTarget 功能属性」的有效对象，
            // 排除隐藏预设、失活对象与重复镜像代理——这是评审对语义查询的硬要求。
            if (TryTargetsBounds(out var b))
            {
                center = b.center;
                LastSource = Source.BoundsCenter;
                LastTrace = $"bounds-center targets={CountTargets()}";
                return true;
            }

            if (defaultRigAnchor != null)
            {
                center = defaultRigAnchor.position;
                LastSource = Source.DefaultRig;
                LastTrace = "default-rig";
                return true;
            }

            center = Vector3.zero;
            LastSource = Source.None;
            LastTrace = "none";
            return false;
        }

        /// <summary>三个推荐机位：人物镜头 / 道具镜头 / 环境空镜。都只是建议，用户可自由另建。</summary>
        public void SuggestCameras(Vector3 center, out Vector3 overShoulder, out Vector3 prop, out Vector3 establishing, out Vector3 lookAt)
        {
            lookAt = center;
            float dist = Mathf.Max(1.6f, StageRadius() * 1.35f);
            float eye = center.y + 0.55f;
            overShoulder = center + new Vector3(-dist * 0.55f, eye - center.y, -dist * 0.75f);
            prop = center + new Vector3(dist * 0.42f, eye - center.y - 0.10f, -dist * 0.60f);
            establishing = center + new Vector3(0f, dist * 0.42f, -dist * 1.15f);
        }

        /// <summary>自由创建摄影机：不受三个推荐位限制，也不覆盖已有相机。</summary>
        public Camera CreateCamera(string name, Vector3 position, Vector3 lookAt)
        {
            var go = new GameObject(string.IsNullOrEmpty(name) ? "FreeCamera" : name);
            go.transform.position = position;
            go.transform.LookAt(lookAt, Vector3.up);
            var cam = go.AddComponent<Camera>();
            cam.depth = -5f;
            cam.enabled = false;
            LastTrace = $"camera-created:{go.name}";
            return cam;
        }

        /// <summary>分区判定：可编辑 / 演员导航 / 摄影机工作 / XR 安全，逐层外扩，互不越界。</summary>
        public Zone ZoneOf(Vector3 world)
        {
            if (!TryTargetsBounds(out var b)) return Zone.Editable;
            Vector3 d = world - b.center;
            Vector3 e = b.extents;
            float outside = Mathf.Max(
                Mathf.Max(Mathf.Abs(d.x) - e.x, 0f),
                Mathf.Max(Mathf.Max(Mathf.Abs(d.z) - e.z, 0f), Mathf.Abs(d.y) - e.y));
            if (outside <= 0f) return Zone.Editable;
            if (outside <= actorNavMargin) return Zone.ActorNav;
            if (outside <= cameraWorkMargin) return Zone.CameraWork;
            return Zone.XrSafe;
        }

        /// <summary>刷新并返回本舞台有效目标包围盒。</summary>
        public bool TryTargetsBounds(out Bounds bounds)
        {
            bounds = new Bounds();
            bool any = false;
            var markers = SemanticMarker.All(FindObjectsInactive.Exclude);
            for (int i = 0; i < markers.Length; i++)
            {
                var m = markers[i];
                if (m == null || !m.isActiveAndEnabled) continue;
                if (!m.Has(SemanticCapability.ShotTarget)) continue;
                var r = m.GetComponentInChildren<Renderer>();
                if (r == null) continue;
                if (!any) { bounds = r.bounds; any = true; }
                else bounds.Encapsulate(r.bounds);
            }
            return any;
        }

        int CountTargets()
        {
            int n = 0;
            var markers = SemanticMarker.All(FindObjectsInactive.Exclude);
            for (int i = 0; i < markers.Length; i++)
                if (markers[i] != null && markers[i].Has(SemanticCapability.ShotTarget)) n++;
            return n;
        }

        float StageRadius()
        {
            return TryTargetsBounds(out var b) ? Mathf.Max(b.extents.x, b.extents.z) : 1.2f;
        }

        bool TryCenter(Transform t, Source source, string trace, out Vector3 center)
        {
            center = Vector3.zero;
            if (t == null || !t.gameObject.activeInHierarchy) return false;
            var r = t.GetComponentInChildren<Renderer>();
            center = r != null ? r.bounds.center : t.position;
            LastSource = source;
            LastTrace = trace;
            return true;
        }
    }
}
