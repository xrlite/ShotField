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

        public UnityEngine.Camera CameraOf(string id) => id == "B" && cameraB != null ? cameraB : cameraA;
        public int CameraCount => (cameraA != null ? 1 : 0) + (cameraB != null ? 1 : 0);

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
            b.stereoTargetEye = a.stereoTargetEye;
            b.enabled = false;
            Debug.Log("[SP01RIG] 建第二台机 SP01ShotCamB（独立对象，非共享 transform）");
            return b;
        }

        /// <summary>切换当前渲染机；另一台保持原位（这就是「真多机位」的可验证点）。</summary>
        public void SetActiveCamera(UnityEngine.Camera cam)
        {
            if (cam == null) return;
            filmCamera = cam;
            if (cameraA != null) cameraA.enabled = cam == cameraA;
            if (cameraB != null) cameraB.enabled = cam == cameraB;
        }

        /// <summary>落位到指定机（位置按沙盘基准 ÷ BaseScale 写本地，朝向按主体世界位置重算）。</summary>
        void ApplyPlacementTo(UnityEngine.Camera cam, Vector3 posBase, Quaternion rotBase, float fov)
        {
            if (cam == null) return;
            var t = cam.transform;
            var stage = t.parent;
            Vector3 local = posBase / BaseScale;
            t.localPosition = local;
            Vector3 world = stage != null ? stage.TransformPoint(local) : local;

            Quaternion rot = rotBase;
            if (lookTarget != null)
            {
                var aim = AimPointOf(lookTarget, aimHeight);
                var d = aim - world;
                if (d.sqrMagnitude > 1e-6f) rot = Quaternion.LookRotation(d.normalized, Vector3.up);
            }
            t.rotation = rot;
            cam.fieldOfView = fov;
        }

        /// <summary>按主体实际可见高度折算瞄准高度（微缩约 0.11m 高，不能硬加真人 1.2m 去瞄天花板）。</summary>
        public static Vector3 AimPointOf(Transform target, float nominalHeight)
        {
            if (target == null) return Vector3.zero;
            if (nominalHeight <= 0.001f) return target.position;
            var r = target.GetComponentInChildren<Renderer>();
            if (r != null && r.bounds.size.y > 0.01f)
            {
                float ratio = Mathf.Clamp(nominalHeight / 1.75f, 0.1f, 0.9f);
                return new Vector3(target.position.x, r.bounds.min.y + r.bounds.size.y * ratio, target.position.z);
            }
            return target.position + Vector3.up * (nominalHeight * Mathf.Clamp(target.lossyScale.y, 0.04f, 1.5f));
        }
    }
}
