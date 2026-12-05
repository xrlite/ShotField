using System;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 三视角落地校准：站姿 / 坐姿 / 蹲姿三档使用姿态下，把 UI 与沙盘的高度基准
    /// 校准到"当前眼高减去一个合适的下沉量"，避免蹲下来做沙盘时面板飘在头顶、
    /// 或者站着时面板卡在胸口。
    ///
    /// 安全边界（这条是硬约束，不要为了"看起来对"去动它）：
    /// 本类**只读取头显相机的世界高度，绝不写入相机或 XROrigin 的位姿/高度偏移**。
    /// 头显相机位置由用户真实身体与硬件追踪决定，任何由软件"抬高/压低眼睛"的做法
    /// 都会导致世界尺度失真和眩晕。本项目已在 TabletopDirector.IsHeadCamera 里
    /// 立过同样的规矩。校准只作用于 UI 层（板的下沉量、沙盘锚点高度）。
    ///
    /// 三档怎么判：按眼高自动分档，也允许外部显式锁定（<see cref="LockPreset"/>）。
    /// </summary>
    [DefaultExecutionOrder(-250)]
    public sealed class ViewHeightCalibration : MonoBehaviour
    {
        public enum ViewPreset { Standing, Seated, Crouched }

        [Header("绑定")]
        public Transform headAnchor;
        public BlockPanelRegistry blockRegistry;
        public TabletopDirector tabletop;

        [Header("分档阈值（眼高，米）")]
        [Tooltip("眼高不低于此值判为站姿。")]
        public float standingMinEyeHeight = 1.45f;

        [Tooltip("眼高不低于此值判为坐姿；低于此值判为蹲姿。")]
        public float seatedMinEyeHeight = 1.05f;

        [Header("各姿态的板下沉量（米）")]
        public float standingDrop = 0.10f;
        public float seatedDrop = 0.07f;
        public float crouchedDrop = 0.05f;

        // 2026-11-29 B-S3/Q2-甲案：沙盘高度改为**固定基准**，与眼高解耦。
        // B1-1 的「眼高 − drop」只能在一个眼高下贴合（1.85→0.876；1.65→0.676 沉桌；3.25→2.276 飞起）。
        // 现 TabletopMini 模式取「桌面顶绝对高度 − 地板偏移」：优先实时读 Table_IvorySlab.bounds.max.y，
        // 读不到才退回 tabletopSurfaceY 字段值；两者都减 tabletopSurfaceOffset 才是 anchor 高度。
        // ⚠️ 不是直接取 0.890 当 anchor：MiniSet_Floor 底面比 anchor 高 0.014，直接取会让沙盘浮 14 mm。
        // 非 mini 模式仍走 _eyeHeight − tabletopDrop，行为不变。保留 Lerp 平滑，切模式不瞬移。
        [Header("沙盘锚点相对眼高的下降量（米，仅非 TabletopMini 模式生效）")]
        public float tabletopDrop = 0.974f;

        [Header("桌面顶绝对高度（米，TabletopMini 模式的固定基准；读不到实际桌面时用此值）")]
        public float tabletopSurfaceY = 0.890f;

        [Tooltip("MiniSet 地板底面相对 anchor 的偏移（米）。anchor = 桌面顶 − 该偏移，地板才贴合桌面。")]
        public float tabletopSurfaceOffset = 0.014f;

        private Renderer _surfaceRenderer;
        private Renderer _miniFloor;
        private MrTabletopBootstrap _tabletopBootstrap;

        [Header("平滑")]
        [Range(1f, 30f)] public float followLerp = 6f;

        private ViewPreset _preset = ViewPreset.Standing;
        private float _eyeHeight = 1.65f;
        private float _targetDrop = 0.10f;
        private bool _locked;
        // 姿态跨档时打一条 [COMFORT-DROP]（不每帧刷），用于回读 targetDrop / actualDrop / limit。
        private ViewPreset _loggedPreset = (ViewPreset)(-1);

        public ViewPreset CurrentPreset => _preset;
        public float EyeHeight => _eyeHeight;

        /// <summary>姿态跨档时触发（不会每帧触发）。</summary>
        public event Action<ViewPreset> PresetChanged;

        private void Awake()
        {
            if (headAnchor == null)
            {
                var cam = Camera.main;
                headAnchor = cam != null ? cam.transform : null;
            }
            if (blockRegistry == null) blockRegistry = FindAnyObjectByType<BlockPanelRegistry>();
            if (tabletop == null) tabletop = FindAnyObjectByType<TabletopDirector>();
            _tabletopBootstrap = FindAnyObjectByType<MrTabletopBootstrap>();
        }

        private void Update()
        {
            if ((headAnchor == null || headAnchor.position.y < 0.30f) && Camera.main != null)
                headAnchor = Camera.main.transform;
            if (headAnchor == null) return;

            _eyeHeight = headAnchor.position.y;
            var detected = Detect(_eyeHeight);
            if (detected != _preset)
            {
                _preset = detected;
                _targetDrop = DropFor(_preset);
                PresetChanged?.Invoke(_preset);
            }

            // 板的下沉量平滑逼近目标，避免跨档时面板跳一下；
            // 写回前按 −20° 垂直舒适带下沿**动态钳制**（保留各身高自适应，但不突破带宽；判据不动）。
            if (blockRegistry != null)
            {
                float target = Mathf.Lerp(blockRegistry.verticalDrop, _targetDrop,
                    Time.deltaTime * followLerp);
                float clamped = blockRegistry.ClampDropToComfortBand(target);
                if (_preset != _loggedPreset)
                {
                    _loggedPreset = _preset;
                    blockRegistry.ComfortDropBand(out float floor, out float ceil);
                    Debug.Log($"[COMFORT-DROP] preset={_preset} targetDrop={_targetDrop:F4} " +
                              $"actualDrop={clamped:F4} band=[{floor:F4},{ceil:F4}] geo={blockRegistry.GeometryReport()}");
                }
                blockRegistry.verticalDrop = clamped;
            }

            ApplyTabletopHeight();
        }

        /// <summary>手动锁定到某一档，忽略自动判定。传 null 解除锁定。</summary>
        public void LockPreset(ViewPreset? preset)
        {
            _locked = preset.HasValue;
            if (!preset.HasValue) return;
            _preset = preset.Value;
            _targetDrop = DropFor(_preset);
            PresetChanged?.Invoke(_preset);
        }

        /// <summary>按眼高判定姿态档。</summary>
        public ViewPreset Detect(float eyeHeight)
        {
            if (_locked) return _preset;
            if (eyeHeight >= standingMinEyeHeight) return ViewPreset.Standing;
            if (eyeHeight >= seatedMinEyeHeight) return ViewPreset.Seated;
            return ViewPreset.Crouched;
        }

        public float DropFor(ViewPreset preset)
        {
            switch (preset)
            {
                case ViewPreset.Seated: return seatedDrop;
                case ViewPreset.Crouched: return crouchedDrop;
                default: return standingDrop;
            }
        }

        /// <summary>
        /// 沙盘锚点高度。TabletopMini 取「桌面顶 − 地板偏移」固定值（与眼高解耦）；
        /// 其他模式仍按眼高下沉。只写 anchor，不碰任何相机。
        /// </summary>
        private void ApplyTabletopHeight()
        {
            if (tabletop == null) return;
            if (_tabletopBootstrap != null && _tabletopBootstrap.Status == "spatial-mesh") return;
            var anchor = tabletop.TabletopAnchor;
            if (anchor == null) return;

            Vector3 pos = anchor.position;
            float targetY = tabletop.currentMode == TabletopDirector.ScaleMode.TabletopMini
                ? TabletopTopY() - tabletopSurfaceOffset
                : _eyeHeight - tabletopDrop;
            if (tabletop.currentMode == TabletopDirector.ScaleMode.TabletopMini)
            {
                var stage = tabletop.CaseStage;
                if (stage == null && _miniFloor == null)
                    _miniFloor = tabletop.tabletopProxyRoot?.Find("MiniSet_Living/MiniSet_Floor")?.GetComponent<Renderer>();
                var floor = stage != null ? stage.miniatureFoundation : _miniFloor;
                if (floor != null && floor.gameObject.activeInHierarchy)
                    targetY = pos.y + TabletopTopY() - floor.bounds.min.y;
            }
            pos.y = Mathf.Lerp(pos.y, targetY, Time.deltaTime * followLerp);
            anchor.position = pos;
        }

        /// <summary>桌面顶世界高度：优先读微缩布景所在的桌盘表面。</summary>
        private float TabletopTopY()
        {
            if (_surfaceRenderer == null)
            {
                var slab = GameObject.Find("Table_Inset") ?? GameObject.Find("Table_IvorySlab");
                if (slab != null) _surfaceRenderer = slab.GetComponent<Renderer>();
            }
            return _surfaceRenderer != null ? _surfaceRenderer.bounds.max.y : tabletopSurfaceY;
        }
    }
}
