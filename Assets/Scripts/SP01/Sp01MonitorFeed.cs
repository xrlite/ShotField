// G3-0 空间监看：把镜头相机的渲染结果送进空间表面。
//
// 分工（不要混）：
//   Unity 侧负责"拍到什么" —— SP01ShotCam 渲染到 RT_ShotMonitor。
//   空间侧负责"显示在哪" —— 每帧把 RT 读成 Texture2D，注册为后端动态纹理，绑到监看面材质。
//
// 边界：不改场景几何、不写盘、不碰时间线与镜头数据。
//   编辑器里只做本地材质预览（把纹理贴到 _BaseMap），后端调用只在 Player 侧发生。

using UnityEngine;
using ByteDance.PICO.SpatialAdapter;
using ShotField.Core;

namespace ShotField.SP01
{
    [DisallowMultipleComponent]
    public sealed class Sp01MonitorFeed : MonoBehaviour
    {
        [Tooltip("镜头相机；留空则找 Stage/SP01ShotCam")]
        public UnityEngine.Camera shotCamera;

        [Tooltip("监看面渲染器；留空则找 Stage/SP01Root/MonitorSurface")]
        public Renderer monitorSurface;

        [Tooltip("送显帧率上限（设备端每帧一次 GPU 读回，压到 15 足够看构图）")]
        public float maxFps = 15f;

        [Tooltip("打开后每帧都送回后端；关掉只注册一次（用于排查是否纹理本身不刷新）")]
        public bool pushEveryFrame = true;

        [Tooltip("设备端是否调用后端动态纹理绑定。默认关闭：v42/v43 实证该通道在设备端不可用（见下方注释），打开会导致应用崩溃。")]
        public bool pushToBackend = false;

        Texture2D m_Tex;
        RenderTexture m_Rt;
        Material m_Mat;
        int m_AssetId = -1;
        float m_NextPush;
        bool m_Logged;

        void Awake()
        {
            if (shotCamera == null)
            {
                var go = GameObject.Find("Stage/SP01ShotCam");
                if (go != null) shotCamera = go.GetComponent<UnityEngine.Camera>();
            }
            if (monitorSurface == null)
            {
                var go = GameObject.Find("Stage/SP01Root/MonitorSurface");
                if (go != null) monitorSurface = go.GetComponent<Renderer>();
            }
            if (shotCamera == null || monitorSurface == null)
            {
                Debug.LogWarning("[SP01] monitor feed missing camera or surface");
                enabled = false;
                return;
            }

            m_Rt = shotCamera.targetTexture;
            if (m_Rt == null)
            {
                Debug.LogWarning("[SP01] shot camera has no targetTexture");
                enabled = false;
                return;
            }

            m_Tex = new Texture2D(m_Rt.width, m_Rt.height, TextureFormat.RGBA32, false);
            m_Tex.name = "SP01_MonitorFeed";
            // 必须用 sharedMaterial：后端按材质 instanceID 路由，实例材质没有对应的后端材质资产。
            // Editor 预览下显式把 RT 绑到 _BaseMap，确保监看面实时出画。
            m_Mat = monitorSurface.sharedMaterial;
            if (Application.isEditor && m_Mat != null && m_Rt != null)
                m_Mat.SetTexture("_BaseMap", m_Rt);
        }

        void OnEnable()
        {
            if (m_Tex == null) return;
            if (Application.isEditor) return;
            if (!pushToBackend) return;
            Register();
        }

        void Register()
        {
            if (m_AssetId >= 0) return;
            m_AssetId = SpatialAdapterRuntime.RegisterDynamicTexture(m_Tex);
            if (m_AssetId < 0)
                Debug.LogWarning("[SP01] monitor register failed (format=" + m_Tex.format + ")");
        }

        void Update()
        {
            if (m_Tex == null || m_Rt == null) return;
            if (Time.unscaledTime < m_NextPush) return;
            m_NextPush = Time.unscaledTime + 1f / Mathf.Max(1f, maxFps);

            shotCamera.Render();

            if (Application.isEditor)
            {
                // 编辑器内只做预览：材质资产的 _BaseMap 已指向这张 RT，渲染完即刷新，不走后端。
                return;
            }

            if (!pushToBackend)
            {
                // 设备端默认不走后端动态纹理。两条实证（2026-12-09）：
                //   v42 传 "_BaseMap" → 后端拒绝："Only '_MainTex' is supported for dynamic texture updates"
                //       （官方文档写 parameterName 被忽略，与实现不符），注册本身成功（id=7945）。
                //   v43 传 "_MainTex" → 后端刷 INVALID_OBJECT/Invalid Resource 后在
                //       libspatialadapter_backend.so 内 std::bad_optional_access 原生崩溃（SIGABRT），应用直接退出。
                // 结论：RenderTexture→动态纹理这条官方通道在当前 6.3.0 设备端不可用，待官方修复或换通道。
                return;
            }

            var prev = RenderTexture.active;
            RenderTexture.active = m_Rt;
            m_Tex.ReadPixels(new Rect(0, 0, m_Rt.width, m_Rt.height), 0, 0);
            m_Tex.Apply(false);
            RenderTexture.active = prev;

            Register();
            if (m_AssetId < 0 || m_Mat == null) return;
            if (!pushEveryFrame) return;

            bool ok = SpatialAdapterRuntime.UpdateMaterialDynamicTexture(m_Mat, m_AssetId, "_MainTex");
            if (!m_Logged)
            {
                m_Logged = true;
                Debug.Log("[SP01] monitor feed bound id=" + m_AssetId + " ok=" + ok + " size=" + m_Rt.width + "x" + m_Rt.height);
            }
        }

        /// <summary>回看：从护照机位轨迹把镜头相机 snap 到指定时间（数据层，不碰动态纹理）。</summary>
        public bool Replay(int shotSequence, float t)
        {
            string folder = Sp01Root.SaveDirOverride;
            if (string.IsNullOrEmpty(folder)) folder = System.Environment.GetEnvironmentVariable("SHOTFIELD_SAVE_DIR");
            if (string.IsNullOrEmpty(folder)) folder = ShotPassportStore.ProjectFolder;
            if (shotCamera == null) return false;
            var dto = ShotPassportStore.LoadLatest("SC01-S" + shotSequence.ToString("00"), folder);
            if (dto == null || dto.cameraTrajectory == null) return false;
            var traj = CameraTrajectory.FromDto(dto.cameraTrajectory);
            if (traj == null) return false;
            var p = traj.Evaluate(t);
            shotCamera.transform.SetPositionAndRotation(p.position, p.rotation);
            shotCamera.fieldOfView = p.fieldOfView;
            return true;
        }
    }
}
