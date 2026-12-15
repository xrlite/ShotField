// HandheldRig：把「机械精确」压成「人拿的」。
//
// 为什么需要它：
//   位置轨求出来的是数学曲线，匀速、无抖动、转向无限平滑——看上去像轨道车，不像肩扛。
//   真人手持有三个特征：①整体有阻尼（手比意图慢半拍）；②有持续低频漂移（呼吸）；③有高频微抖（肌肉）。
//   三者叠上去，同一段推轨立刻从「CG」变「实拍」。
//
// 为什么要 SetBase/Snap 而不是直接读 transform：
//   如果 LateUpdate 里既读 transform 又写 transform，会把上一帧的抖动当成下一帧的基准，误差累积成漂移。
//   所以由调用方（CameraEntityHost）每帧喂「干净基准」，本组件只负责在基准上叠一层，单向输出。
//
// 三档：Light（轻手持/稳像） / Medium（肩扛） / Heavy（跟跑）。Off 不抖也不阻尼。

using ShotField.Core;
using UnityEngine;

namespace ShotField.SP01
{
    [DefaultExecutionOrder(100)]
    [DisallowMultipleComponent]
    public sealed class HandheldRig : MonoBehaviour
    {
        [Tooltip("由 CameraEntityHost 每帧写入；留空则用本物体 transform 作为输出")]
        public Transform output;

        [Header("档位")]
        public HandheldLevel level = HandheldLevel.Off;

        [Tooltip("阻尼时间（秒）。0 = 无阻尼直通；0.1~0.3 接近真人肩扛")]
        public float damping = 0.18f;

        [Header("三档幅度（米 / 度 / 赫兹）")]
        public float lightAmplitude = 0.004f;
        public float lightRotation = 0.22f;
        public float mediumAmplitude = 0.011f;
        public float mediumRotation = 0.55f;
        public float heavyAmplitude = 0.026f;
        public float heavyRotation = 1.30f;

        [Tooltip("高频手抖的基准频率，三档会各自缩放它")]
        public float shakeFrequency = 1.4f;

        [Tooltip("低频漂移（呼吸）相对高频的比例")]
        public float driftRatio = 0.35f;

        Vector3 m_BasePos;
        Quaternion m_BaseRot = Quaternion.identity;
        bool m_HasBase;

        Vector3 m_Pos;
        Quaternion m_Rot = Quaternion.identity;
        bool m_Ready;

        float m_Seed;

        Transform Out => output != null ? output : transform;

        void Awake()
        {
            m_Seed = Random.value * 100f;
            m_Pos = transform.position;
            m_Rot = transform.rotation;
        }

        /// <summary>喂干净基准（不含抖动）。每帧调用。</summary>
        public void SetBase(Vector3 position, Quaternion rotation)
        {
            m_BasePos = position;
            m_BaseRot = rotation;
            m_HasBase = true;

            if (!m_Ready)
            {
                // 第一帧直接就位，避免从原点滑过来。
                m_Pos = position;
                m_Rot = rotation;
                m_Ready = true;
            }
        }

        /// <summary>切机位 / 瞬移时用，跳过阻尼直接到位。</summary>
        public void Snap(Vector3 position, Quaternion rotation)
        {
            SetBase(position, rotation);
            m_Pos = position;
            m_Rot = rotation;
            Apply(0f);
        }

        /// <summary>清空手持基准：由 Sp01ShotRig / 回看接管相机时调用，防止旧基准每帧回拉。</summary>
        public void ClearBase()
        {
            m_HasBase = false;
            m_Ready = false;
        }

        void LateUpdate()
        {
            if (!m_HasBase) return;
            if (level == HandheldLevel.Off && (Sp01Session.Replaying || Sp01ExportBridge.FilmBusy)) return;

            float dt = Time.unscaledDeltaTime;
            if (damping > 0.0001f && level != HandheldLevel.Off)
            {
                float k = 1f - Mathf.Exp(-dt / damping);
                m_Pos = Vector3.Lerp(m_Pos, m_BasePos, k);
                m_Rot = Quaternion.Slerp(m_Rot, m_BaseRot, k);
            }
            else
            {
                m_Pos = m_BasePos;
                m_Rot = m_BaseRot;
            }

            Apply(Time.unscaledTime);
        }

        void Apply(float t)
        {
            var outT = Out;
            if (outT == null) return;

            if (level == HandheldLevel.Off)
            {
                outT.SetPositionAndRotation(m_Pos, m_Rot);
                return;
            }

            GetProfile(out float posAmp, out float rotAmp, out float freq);

            float f = shakeFrequency * freq;
            float dry = f * driftRatio;

            // 三路独立噪声：x / y / z 用不同切片，避免三轴同相导致「一起点头」。
            float sx = Noise(t, f, 0.0f) + 0.35f * Noise(t, dry, 11.0f);
            float sy = Noise(t, f, 3.7f) + 0.35f * Noise(t, dry, 17.0f);
            float sz = Noise(t, f, 7.1f) + 0.35f * Noise(t, dry, 23.0f);

            var offset = new Vector3(sx, sy, sz) * posAmp;
            // 抖动在相机空间里加，不随世界朝向歪——人抖的是「画面」，不是「世界」。
            var worldOffset = m_Rot * offset;

            float rx = Noise(t, f * 0.8f, 31.0f) * rotAmp;
            float ry = Noise(t, f * 0.8f, 37.0f) * rotAmp;
            float rz = Noise(t, f * 0.6f, 41.0f) * rotAmp * 0.5f;

            outT.SetPositionAndRotation(
                m_Pos + worldOffset,
                m_Rot * Quaternion.Euler(rx, ry, rz));
        }

        float Noise(float t, float freq, float channel)
        {
            float v = Mathf.PerlinNoise(m_Seed + channel, t * freq + channel * 0.61f);
            return v * 2f - 1f;
        }

        void GetProfile(out float posAmp, out float rotAmp, out float freq)
        {
            switch (level)
            {
                case HandheldLevel.Heavy:
                    posAmp = heavyAmplitude; rotAmp = heavyRotation; freq = 0.9f; break;
                case HandheldLevel.Medium:
                    posAmp = mediumAmplitude; rotAmp = mediumRotation; freq = 1.2f; break;
                default:
                    posAmp = lightAmplitude; rotAmp = lightRotation; freq = 1.6f; break;
            }
        }
    }
}
