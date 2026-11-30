using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 程序化步态：正弦驱动人形部件的 Transform，不引入骨骼/Animator。
    ///
    /// 频率推导：步频 f = 概念速度 / 步长，步长 = 0.75 × 身高。
    /// 「概念速度」= 代理的世界位移 ÷ miniScale —— 沙盘上 8.5 cm 的人走 1.35 m/s 的概念速度时，
    /// 世界位移只有 0.0675 m/s，直接拿世界速度算步频会慢 20 倍。
    ///
    /// 相位严格整数帧可复现：只依赖 Time.deltaTime 累加，不做随机。
    /// </summary>
    [RequireComponent(typeof(TabletopProxyVisual))]
    public sealed class TabletopProxyGait : MonoBehaviour
    {
        [Header("幅度")]
        [Tooltip("腿前后摆幅（度）。规格 25–35。")]
        public float legSwingDeg = 30f;
        [Tooltip("臂前后摆幅（度）。规格 10–15，与同侧腿反向。")]
        public float armSwingDeg = 12f;
        [Tooltip("躯干上下起伏，按身高百分比。规格 1–2%。")]
        public float bobPercent = 0.015f;

        [Header("速度与淡入淡出")]
        [Tooltip("低于此概念速度视为静止（m/s）。")]
        public float movingThreshold = 0.08f;
        [Tooltip("起停淡入淡出时长（秒）。规格 0.15。")]
        public float blendTime = 0.15f;

        private TabletopProxyVisual _visual;
        private Vector3 _lastWorldPos;
        private bool _hasLast;
        private float _phase;          // 弧度
        private float _blend;          // 0=静止 1=满幅
        private float _blendTarget;
        private float _conceptSpeed;   // m/s（概念尺度）
        private float _bodyBaseY;

        /// <summary>当前步态相位（弧度），验收采样用。</summary>
        public float Phase => _phase;
        /// <summary>当前淡入淡出权重 0–1。</summary>
        public float Blend => _blend;
        /// <summary>当前概念速度（m/s）。</summary>
        public float ConceptSpeed => _conceptSpeed;

        /// <summary>腿/臂当前角度（度），验收直接读。</summary>
        public float LegLDeg => _visual != null && _visual.LegL != null ? Normalize(_visual.LegL.localEulerAngles.x) : 0f;
        public float LegRDeg => _visual != null && _visual.LegR != null ? Normalize(_visual.LegR.localEulerAngles.x) : 0f;
        public float ArmLDeg => _visual != null && _visual.ArmL != null ? Normalize(_visual.ArmL.localEulerAngles.x) : 0f;
        public float ArmRDeg => _visual != null && _visual.ArmR != null ? Normalize(_visual.ArmR.localEulerAngles.x) : 0f;

        private static float Normalize(float a) => a > 180f ? a - 360f : a;

        private void Awake()
        {
            _visual = GetComponent<TabletopProxyVisual>();
            _lastWorldPos = transform.position;
            _hasLast = true;
        }

        private void LateUpdate()
        {
            if (_visual == null) return;
            var pos = transform.position;
            float dt = Mathf.Max(1e-4f, Time.deltaTime);
            float worldSpeed = _hasLast ? Vector3.Distance(pos, _lastWorldPos) / dt : 0f;
            _lastWorldPos = pos;
            _hasLast = true;

            float miniScale = Mathf.Max(1e-4f, Mathf.Abs(transform.lossyScale.y));
            // 概念速度：沙盘世界速度 ÷ 缩放 = 真人大小的等效速度
            _conceptSpeed = worldSpeed / (miniScale > 0.001f ? miniScale : 1f);

            _blendTarget = _conceptSpeed >= movingThreshold ? 1f : 0f;
            float rate = 1f / Mathf.Max(0.01f, blendTime);
            _blend = Mathf.MoveTowards(_blend, _blendTarget, rate * dt);

            // 步频 = 概念速度 / 步长；步长 = 0.75 × 身高
            float stride = 0.75f * Mathf.Max(0.2f, _visual.realHeight);
            float freq = stride > 0.01f ? _conceptSpeed / stride : 0f;
            _phase += 2f * Mathf.PI * freq * dt;
            if (_phase > Mathf.PI * 2f) _phase -= Mathf.PI * 2f;

            Apply();
        }

        private void Apply()
        {
            float leg = legSwingDeg * _blend;
            float arm = armSwingDeg * _blend;

            // 双腿相位差 180°
            if (_visual.LegL != null)
                _visual.LegL.localRotation = Quaternion.Euler(Mathf.Sin(_phase) * leg, 0f, 0f);
            if (_visual.LegR != null)
                _visual.LegR.localRotation = Quaternion.Euler(Mathf.Sin(_phase + Mathf.PI) * leg, 0f, 0f);

            // 手臂与同侧腿反向
            if (_visual.ArmL != null)
                _visual.ArmL.localRotation = Quaternion.Euler(-Mathf.Sin(_phase) * arm, 0f, 0f);
            if (_visual.ArmR != null)
                _visual.ArmR.localRotation = Quaternion.Euler(-Mathf.Sin(_phase + Mathf.PI) * arm, 0f, 0f);

            // 躯干起伏：周期 = 一个步幅（两步），所以用 2× 相位
            if (_visual.BodyRoot != null)
            {
                if (_bodyBaseY == 0f) _bodyBaseY = _visual.BodyRoot.localPosition.y;
                float bob = Mathf.Abs(Mathf.Sin(_phase)) * bobPercent * _visual.realHeight * _blend;
                var lp = _visual.BodyRoot.localPosition;
                _visual.BodyRoot.localPosition = new Vector3(lp.x, _bodyBaseY + bob, lp.z);
            }
        }

        /// <summary>给验收用：手动推进相位（不依赖真实移动）。</summary>
        public void ForceBlend(float value)
        {
            _blend = Mathf.Clamp01(value);
            _blendTarget = _blend;
        }

        /// <summary>给验收用：直接设相位并按当前相位应用一次。</summary>
        public void SetPhase(float radians)
        {
            _phase = radians;
            Apply();
        }
    }
}
