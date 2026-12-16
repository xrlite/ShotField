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
        [Tooltip("沙盘态：原值约 0.16–0.30，抬升暗部与前景角色可读性同时保留夜景基调")]
        public Color sandboxAmbient = new Color(0.46f, 0.48f, 0.52f, 1f);
        [Tooltip("1:1 态：原值 0.16–0.24，朝下的面（雨棚底、门楣内侧）会渲成纯黑；抬到 0.32 一档")]
        public Color oneToOneAmbient = new Color(0.320f, 0.340f, 0.380f, 1f);

        [Header("沙盘主相机背景")]
        [Tooltip("原值 (0.085,0.095,0.115) 近黑；抬到深灰石板色，让暗部剪影与角色清晰分离")]
        public bool liftCameraBackground = true;
        public Color sandboxBackground = new Color(0.160f, 0.175f, 0.205f, 1f);

        [Header("片中机背景（白模参考帧 / 成片）")]
        [Tooltip("片中机背景同样近黑，抬到深灰后主体可读，夜景基调不变")]
        public bool liftFilmCameraBackground = true;
        public Color filmBackground = new Color(0.155f, 0.170f, 0.200f, 1f);

        [Header("主示范场补光与边界层次")]
        public bool enableShowcasePolish = true;

        ScaleRig m_Rig;
        Sp01ShotRig m_ShotRig;
        bool m_Init;
        bool m_LastOne;
        bool m_LastExample;
        GameObject m_ShowcaseRig;

        void Update()
        {
            if (m_Rig == null) m_Rig = FindAnyObjectByType<ScaleRig>();
            if (m_Rig == null) return;
            bool one = m_Rig.IsOneToOne;
            bool example = Sp01Projects.Example;
            if (m_Init && one == m_LastOne && example == m_LastExample) return;
            m_Init = true;
            m_LastOne = one;
            m_LastExample = example;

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
            SyncShowcasePolish(example && !one);
        }

        void SyncShowcasePolish(bool active)
        {
            bool show = enableShowcasePolish && active;
            if (!show)
            {
                if (m_ShowcaseRig != null && m_ShowcaseRig.activeSelf) m_ShowcaseRig.SetActive(false);
                return;
            }
            if (m_ShowcaseRig == null) BuildShowcaseRig();
            if (m_ShowcaseRig != null && !m_ShowcaseRig.activeSelf) m_ShowcaseRig.SetActive(true);
        }

        void BuildShowcaseRig()
        {
            m_ShowcaseRig = new GameObject("Sp01ShowcasePolishRig");
            m_ShowcaseRig.transform.SetParent(transform, false);

            // 方向光不触发 ScaleRig.Lights 的近距离点光反平方压暗，可安全抬出便利店与街口角色的体积与剪影层次。
            AddDirectional("ShowcaseMoonKey", Quaternion.Euler(44f, -32f, 0f),
                new Color(0.88f, 0.93f, 1.00f), 0.72f, LightShadows.Soft, 0.35f);
            AddDirectional("ShowcaseWarmBounce", Quaternion.Euler(20f, 145f, 0f),
                new Color(1.00f, 0.90f, 0.76f), 0.28f, LightShadows.None, 0f);

            // 仅视觉层的沙盘边界框与工作台底座：IgnoreRaycast + 无碰撞体，不动任何命中盒、NavMesh 与摆放边界。
            var center = new Vector3(0f, -0.006f, -0.188f);
            const float fw = 2.50f, fd = 2.125f;
            AddTrim("OuterPlinth", center + new Vector3(0f, -0.032f, 0f), new Vector3(fw * 0.96f, 0.056f, fd * 0.96f),
                new Color(0.085f, 0.098f, 0.118f, 1f));
            AddRimLoop("OuterRim", center + new Vector3(0f, 0.002f, 0f), fw, fd, 0.014f, 0.004f,
                new Color(0.26f, 0.30f, 0.35f, 1f));
            AddTrim("OuterGoldEdge", center + new Vector3(0f, 0.003f, -fd * 0.5f + 0.006f), new Vector3(fw, 0.003f, 0.010f),
                new Color(0.80f, 0.65f, 0.34f, 1f));
            AddRimLoop("StageZoneFrame", new Vector3(0f, -0.003f, -0.176f), 1.56f, 1.32f, 0.008f, 0.003f,
                new Color(0.36f, 0.42f, 0.48f, 1f));
        }

        void AddDirectional(string name, Quaternion rot, Color col, float intensity, LightShadows shadows, float shadowStrength)
        {
            var go = new GameObject(name);
            go.transform.SetParent(m_ShowcaseRig.transform, false);
            go.transform.rotation = rot;
            var l = go.AddComponent<Light>();
            l.type = LightType.Directional;
            l.color = col;
            l.intensity = intensity;
            l.shadows = shadows;
            l.shadowStrength = shadowStrength;
        }

        void AddRimLoop(string prefix, Vector3 center, float w, float d, float thick, float h, Color col)
        {
            AddTrim(prefix + "_N", center + new Vector3(0f, 0f, d * 0.5f), new Vector3(w + thick, h, thick), col);
            AddTrim(prefix + "_S", center + new Vector3(0f, 0f, -d * 0.5f), new Vector3(w + thick, h, thick), col);
            AddTrim(prefix + "_W", center + new Vector3(-w * 0.5f, 0f, 0f), new Vector3(thick, h, d), col);
            AddTrim(prefix + "_E", center + new Vector3(w * 0.5f, 0f, 0f), new Vector3(thick, h, d), col);
        }

        void AddTrim(string name, Vector3 pos, Vector3 scale, Color col)
        {
            var prefab = Resources.Load<GameObject>("UI/ModelBlockF9E6BC");
            var go = prefab != null ? Instantiate(prefab, m_ShowcaseRig.transform, false)
                                    : GameObject.CreatePrimitive(PrimitiveType.Cube);
            if (prefab == null) go.transform.SetParent(m_ShowcaseRig.transform, false);
            go.name = name;
            go.layer = 2; // Ignore Raycast：仅作视觉轮廓，不挡点击与射线
            var collider = go.GetComponent<Collider>();
            if (collider != null) Destroy(collider);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            var mr = go.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.sharedMaterial = Sp01RailGfx.BlockMaterial(col);
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = true;
            }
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
