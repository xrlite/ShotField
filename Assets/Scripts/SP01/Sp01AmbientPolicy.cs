// 沙盘 / 1:1 的环境光底线：把场景从「近黑」拉到「可读」，同时保留夜景基调。
//
// 为什么需要（2026-12-12 实测）：
//   SP01_Studio 的环境光是 Flat、颜色 (0.160,0.170,0.190)、无天空盒，相机背景 (0.085,0.095,0.115)。
//   Sp01World.buildOnAwake=false，它那套「明亮通透」的环境光与主/补光根本没生效。
//   结果沙盘 1280×720 均值亮度 26.9/255、暗像素 95.2%，导出的 12 张白模帧同样 81%–91% 暗像素，
//   「白模参考视频」不可用。1:1 靠 EnvStore/FullScale 的 8 盏灯是亮的（146.9），所以只调沙盘。
//
// 边界：只改 RenderSettings 的环境光与主相机纯色背景，不动任何灯、不动材质、不动场景资产。
//   两个值都是 public 字段，导演要更暗/更亮直接改数即可；改回 0.16 就回到原样。

using UnityEngine;
using UnityEngine.Rendering;

namespace ShotField.SP01
{
    [DisallowMultipleComponent]
    public sealed class Sp01AmbientPolicy : MonoBehaviour
    {
        [Header("环境光（线性）")]
        [Tooltip("沙盘态：原值约 0.16–0.19，抬到可读但不破夜景")]
        public Color sandboxAmbient = new Color(0.30f, 0.31f, 0.33f, 1f);
        [Tooltip("1:1 态：原值 0.16–0.19，朝下的面（雨棚底、门楣内侧）会渲成纯黑；抬到 0.24 一档")]
        public Color oneToOneAmbient = new Color(0.240f, 0.250f, 0.270f, 1f);

        [Header("沙盘主相机背景")]
        [Tooltip("原值 (0.085,0.095,0.115) 近黑；抬到深灰，避免整帧读成黑屏")]
        public bool liftCameraBackground = true;
        public Color sandboxBackground = new Color(0.130f, 0.140f, 0.160f, 1f);

        [Header("片中机背景（白模参考帧 / 成片）")]
        [Tooltip("片中机背景同样近黑，导出的白模帧 76%–83% 是暗像素；抬到深灰后主体可读，夜景基调不变")]
        public bool liftFilmCameraBackground = true;
        public Color filmBackground = new Color(0.130f, 0.140f, 0.160f, 1f);

        ScaleRig m_Rig;
        Sp01ShotRig m_ShotRig;
        bool m_Init;
        bool m_LastOne;

        void Update()
        {
            if (m_Rig == null) m_Rig = FindAnyObjectByType<ScaleRig>();
            if (m_Rig == null) return;
            bool one = m_Rig.IsOneToOne;
            if (m_Init && one == m_LastOne) return;
            m_Init = true;
            m_LastOne = one;

            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientIntensity = 1f;
            RenderSettings.ambientLight = one ? oneToOneAmbient : sandboxAmbient;

            if (liftCameraBackground && !one)
            {
                var cam = Camera.main;
                if (cam != null && cam.clearFlags == CameraClearFlags.SolidColor)
                    cam.backgroundColor = sandboxBackground;
            }
            ApplyFilmBackground();
        }

        /// <summary>片中机背景与尺度无关，但机位可能被重建，所以每次状态变化都补一次。</summary>
        void ApplyFilmBackground()
        {
            if (!liftFilmCameraBackground) return;
            if (m_ShotRig == null) m_ShotRig = FindAnyObjectByType<Sp01ShotRig>();
            if (m_ShotRig == null) return;
            Tint(m_ShotRig.filmCamera);
            Tint(m_ShotRig.cameraB);
        }

        void Tint(UnityEngine.Camera cam)
        {
            if (cam == null) return;
            // 片中机渲的是独立帧（监看 / 导出 RT）：Depth 清屏不清颜色，背景会留黑。
            // 原实现只给 SolidColor 相机上色，而场景里片中机是 Depth，于是「抬亮背景」根本没生效，
            // 导出的白模帧 / 成片背景一直近黑。这里只对片中机强制纯色清屏，不动空间主相机（它保持 Depth）。
            if (cam.clearFlags != CameraClearFlags.SolidColor) cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = filmBackground;
        }
    }
}
