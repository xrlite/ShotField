// 多机位实体层（partial）：一台机位 = 一台真实 Camera 对象，不再共用同一台。
//
// 旧口径：A/B 两套轨迹喂同一台 filmCamera，切机就是改同一台相机的 transform。
// 新口径：cameraA / cameraB 是两台独立对象，各自保留自己的位姿与 fov；切换只切
//         「哪台在渲染」，另一台原地不动。设备端仍然只激活一台（多路 RT 在 6.3.0 是死路），
//         但数据层与对象层已经是真多机位，监视器按需切机抓帧即可拿到不同画面。
//
// 兼容：filmCamera 仍指向「当前机」，旧调用方（护照抓取、监视器、导出）无需改。

using UnityEngine;

namespace ShotField.SP01
{
    public sealed partial class Sp01ShotRig
    {
        [Tooltip("A 机（默认就是 SP01ShotCam）")]
        public UnityEngine.Camera cameraA;

        [Tooltip("B 机；留空则运行时自动建一台 SP01ShotCamB")]
        public UnityEngine.Camera cameraB;

        [Tooltip("A 机自由朝向：用户亲手转过之后置 true，落位时不再自动瞄主体")]
        public bool freeLookA;
        [Tooltip("B 机自由朝向：同上")]
        public bool freeLookB;

        public bool IsFreeLook(string id) => id == "B" ? freeLookB : freeLookA;
        public void SetFreeLook(string id, bool free) { if (id == "B") freeLookB = free; else freeLookA = free; }
        public bool ToggleFreeLook(string id) { bool v = !IsFreeLook(id); SetFreeLook(id, v); return v; }

        public UnityEngine.Camera CameraOf(string id) => id == "B" && cameraB != null ? cameraB : cameraA;
        public int CameraCount => (cameraA != null ? 1 : 0) + (cameraB != null ? 1 : 0);

        /// <summary>按实体 ID 找素材库拖出来的相机（它的 Camera 组件就挂在实体自身上）。</summary>
        public static UnityEngine.Camera FindCameraItem(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (var item in UnityEngine.Object.FindObjectsByType<Sp01CameraItem>(FindObjectsInactive.Include))
                if (item != null && item.GetComponent<Sp01Piece>()?.pieceId == id) return item.Camera;
            return null;
        }

        /// <summary>
        /// 把指定相机摆到「沙盘基准世界坐标」的位姿，方向用轨迹自带的那一个，不重瞄主体。
        /// A/B 走 ApplyPlacementTo（要锁主体）；用户自己拖出来的相机用它自己拍下来的位姿。
        /// </summary>
        public void PlaceCameraAt(UnityEngine.Camera cam, Vector3 posBase, Quaternion rotBase, float fov)
        {
            if (cam == null) return;
            cam.transform.localPosition = posBase / BaseScale;
            cam.transform.rotation = rotBase;
            cam.fieldOfView = fov;
        }

        /// <summary>Awake 里解析两台机；A 找不到就停用整套 AB 机位。</summary>
        void ResolveCameras()
        {
            if (filmCamera == null)
            {
                var go = GameObject.Find("Stage/SP01ShotCam");
                if (go != null) filmCamera = go.GetComponent<UnityEngine.Camera>();
            }
            cameraA = filmCamera;
            if (cameraA == null) return;

            if (cameraB == null) cameraB = FindSecondCamera(cameraA);
            if (cameraB == null) cameraB = BuildSecondCamera(cameraA);
            SetActiveCamera(cameraA);
            // 两台机都要有看得见、点得到的机身，否则「调整机位」在设备上没有入口。
            Sp01CamBody.Ensure(cameraA, "A");
            Sp01CamBody.Ensure(cameraB, "B");
        }

        static UnityEngine.Camera FindSecondCamera(UnityEngine.Camera a)
        {
            var parent = a.transform.parent;
            var go = parent != null ? parent.Find("SP01ShotCamB") : null;
            return go != null ? go.GetComponent<UnityEngine.Camera>() : null;
        }

        /// <summary>复制 A 的成像参数，建立一台独立 B 机；默认关闭，切到 B 才渲染。</summary>
        static UnityEngine.Camera BuildSecondCamera(UnityEngine.Camera a)
        {
            var go = new GameObject("SP01ShotCamB");
            go.transform.SetParent(a.transform.parent, false);
            go.transform.localPosition = a.transform.localPosition;
            go.transform.localRotation = a.transform.localRotation;
            go.transform.localScale = Vector3.one;

            var b = go.AddComponent<UnityEngine.Camera>();
            b.clearFlags = a.clearFlags;
            b.backgroundColor = a.backgroundColor;
            b.cullingMask = a.cullingMask;
            b.fieldOfView = a.fieldOfView;
            b.nearClipPlane = a.nearClipPlane;
            b.farClipPlane = a.farClipPlane;
            b.aspect = a.aspect;
            b.depth = a.depth + 1f;
            b.targetDisplay = a.targetDisplay;
            b.enabled = false;
            Debug.Log("[SP01RIG] 建第二台机 SP01ShotCamB（独立对象，非共享 transform）");
            return b;
        }

        /// <summary>切换当前机；另一台保持原位（这就是「真多机位」的可验证点）。</summary>
        /// <remarks>
        /// 两台机都不常开。静帧卡（Sp01MonitorStill）、监视器抓帧（Sp01MonitorDesk.Render）、
        /// 白模帧与成片录制（PrevisCameraRender / VideoRecorderController.ReadRgba）全部是
        /// 「点亮 → Render → 还原」的按需渲染，没有一个依赖相机常开。
        /// 常开的代价是每帧把整场景再渲染一遍：实测关掉后沙盘 Draw Calls 406 → 206、
        /// 三角面 209,522 → 104,769、SetPass 40 → 23（2026-12-12，1280×720，Profiler）。
        /// </remarks>
        public void SetActiveCamera(UnityEngine.Camera cam)
        {
            if (cam == null) return;
            filmCamera = cam;
            // 只切「哪台是当前机」，不点亮任何一台：需要画面的人自己点亮并还原。
            if (cameraA != null) cameraA.enabled = false;
            if (cameraB != null) cameraB.enabled = false;
        }

        /// <summary>落位到指定机（位置按沙盘基准 ÷ BaseScale 写本地，朝向按主体世界位置重算）。</summary>
        void ApplyPlacementTo(UnityEngine.Camera cam, Vector3 posBase, Quaternion rotBase, float fov)
        {
            if (cam == null) return;
            if (cam.TryGetComponent<HandheldRig>(out var hh) && hh.level == ShotField.Core.HandheldLevel.Off)
                hh.ClearBase();
            var t = cam.transform;
            var stage = t.parent;
            Vector3 local = posBase / BaseScale;
            t.localPosition = local;
            Vector3 world = stage != null ? stage.TransformPoint(local) : local;

            Quaternion rot = rotBase;
            // 锁主体是默认口径；用户亲手转过的那台机（自由朝向）不再被主体拉回去。
            if (lookTarget != null && !IsFreeLook(cam == cameraB ? "B" : "A"))
            {
                var aim = AimPointOf(lookTarget, aimHeight);
                var d = aim - world;
                if (d.sqrMagnitude > 1e-6f) rot = Quaternion.LookRotation(d.normalized, Vector3.up);
            }
            t.rotation = rot;
            cam.fieldOfView = fov;
        }

        /// <summary>按主体稳定根坐标与缩放射算瞄准高度（不读动态 Renderer.bounds，避免步态骨骼起伏导致镜头上下抖动）。</summary>
        public static Vector3 AimPointOf(Transform target, float nominalHeight)
        {
            if (target == null) return Vector3.zero;
            if (nominalHeight <= 0.001f) return target.position;
            if (target.TryGetComponent<Sp01WorldItem>(out var item) && item.Actor)
            {
                var box = target.GetComponentInChildren<BoxCollider>();
                if (box)
                {
                    float ratio = Mathf.Clamp01(nominalHeight / 1.75f);
                    return box.transform.TransformPoint(box.center + Vector3.up * ((ratio-.5f)*box.size.y));
                }
            }
            float scaleY = Mathf.Clamp(target.lossyScale.y, 0.04f, 1.5f);
            return target.position + Vector3.up * (nominalHeight * scaleY);
        }
    }
}
