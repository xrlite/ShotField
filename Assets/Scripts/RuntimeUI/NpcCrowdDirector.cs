using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 群体调度器（沙盘层执行器）：把「题材配方」翻译成每具沙盘代理的站位与朝向。
    /// 军队 / 星舰 / 海战 / 城镇 不各写一套，只换 <see cref="NpcScenarioSpec"/>。
    ///
    /// 尺度分工：沙盘看宏大场面，1:1 看近景试戏。大场面 NPC 只存在于沙盘层，
    /// 因此本类只驱动 TabletopProxyFollower 所挂的沙盘代理，不碰 NavMesh / ActorNavigator。
    /// 共享大脑、分尺度执行：解算（<see cref="NpcFormationSolver"/>）与判定（<see cref="NpcUtilityBrain"/>）
    /// 都是纯函数，两个尺度共用；本类只负责沙盘这一侧的执行。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NpcCrowdDirector : MonoBehaviour
    {
        [Header("题材配方")]
        public NpcScenarioSpec spec = NpcScenarioSpec.Army();

        [Header("运行")]
        public bool enabledScenario = true;
        [Tooltip("决策节拍（秒）。移动端不要低于 0.4，否则每帧都在算。")]
        public float tickSeconds = 0.6f;
        [Tooltip("台面半径（世界米）。默认取 Table_IvorySlab 的 x 半径。")]
        public float tableRadius = 0.39f;

        private readonly NpcProxyTakeover _takeover = new NpcProxyTakeover();
        private TabletopDirector _tabletop;
        private float _nextTick;
        private float _progress;          // 0..1，推进阶段
        private bool _validated;

        public string ScenarioName => spec != null ? spec.displayName : "无";
        public float Progress => _progress;
        public int ProxyCount => _takeover.Count;
        public bool IsTakenOver => _takeover.IsTakenOver;

        private void Awake()
        {
            _tabletop = FindAnyObjectByType<TabletopDirector>();
            CollectProxies();
            _nextTick = Time.time + 1.2f;
        }

        /// <summary>切题材：只换数据，不动场景。</summary>
        public void ApplySpec(NpcScenarioSpec next)
        {
            if (next == null) return;
            spec = next;
            _progress = 0f;
            _validated = false;
            Debug.Log($"[Crowd] spec={next.displayName} formation={next.formation} factions={next.factions}");
        }

        /// <summary>spec 层自检只警告一次；换题材（ApplySpec）时复位重打。不阻止运行。</summary>
        private void ValidateOnce(int[] fCount)
        {
            if (_validated || fCount == null || fCount.Length == 0) return;
            _validated = true;
            int per = fCount[0];
            for (int k = 1; k < fCount.Length; k++) per = Mathf.Max(per, fCount[k]);
            var warn = spec != null ? spec.ValidateFor(per) : null;
            if (!string.IsNullOrEmpty(warn)) Debug.LogWarning(warn);
        }

        public bool SetScenarioEnabled(bool on)
        {
            enabledScenario = on;
            if (!on) ReleaseTakeover();
            return enabledScenario;
        }

        private void OnDisable() => ReleaseTakeover();

        private void OnDestroy() => ReleaseTakeover();

        private void Update()
        {
            if (!enabledScenario || spec == null)
            {
                ReleaseTakeover();
                return;
            }

            BeginTakeover();
            if (Time.time < _nextTick) return;
            _nextTick = Time.time + Mathf.Max(0.4f, tickSeconds);

            ApplyFormation();
        }

        // ---- 代理接管（借还细节在 NpcProxyTakeover，本类只管时机）----

        private void CollectProxies() =>
            _takeover.Bind(_tabletop != null ? _tabletop.tabletopProxyRoot : null);

        private void BeginTakeover()
        {
            // 与拆分前一致：只在首次接管前补一次收集，之后不再重复分配
            if (_takeover.Count == 0 && !_takeover.IsTakenOver) CollectProxies();
            _takeover.Takeover();
        }

        private void ReleaseTakeover() => _takeover.Release();

        // ---- 编队执行 ----

        private void ApplyFormation()
        {
            int total = _takeover.Count;
            if (total == 0) return;

            ResolveFrame(out var center, out var forward);

            float dt = Mathf.Max(0.4f, tickSeconds);
            _progress = Mathf.Clamp01(_progress + spec.advanceSpeed * dt * 4f);

            int factions = Mathf.Max(1, spec.factions);

            // 每阵营实到人数与起始下标。不用 total/factions 整除——阵营数除不尽时首尾两阵营会错位。
            var fCount = new int[factions];
            var fStart = new int[factions];
            for (int i = 0; i < total; i++)
            {
                int fi = factions <= 1 ? 0 : Mathf.Min(i * factions / Mathf.Max(total, 1), factions - 1);
                if (fCount[fi] == 0) fStart[fi] = i;
                fCount[fi]++;
            }
            ValidateOnce(fCount);

            // 阵营统一推进量：受 holdRange 限幅。progress=1 时两组正好停在 holdRange 间距上，不会互相穿过。
            // 推进是「阵营」属性，不是「个体」属性——个体差异只体现为 Wander 抖动与 Retreat。
            float gap = Mathf.Max(spec.engageRange, 0.2f) * 0.9f * tableRadius;
            float minSep = spec.holdRange * tableRadius;
            float budget = Mathf.Max(0f, (gap - minSep) * 0.5f);
            // 抖动幅度按「间距」定，不按 spread：spacing×0.75 ≈ 3 个身位（代理本体 5 mm），
            // 视觉是"站在自己的位置上踱步"，不是瞬移。
            float jitterRadius = spec.spacing * tableRadius * 0.75f;
            // 撤离量固定、与 progress 无关。若用 advanceVec 做撤离，progress=0 时它是零向量，
            // 退避意图会在开局几秒内隐形；所以单独给一个以 holdRange 为基准的步长。
            float retreatStep = minSep * 0.5f;

            for (int i = 0; i < total; i++)
            {
                var proxy = _takeover.ProxyAt(i);
                if (proxy == null) continue;

                int faction = factions <= 1 ? 0 : Mathf.Min(i * factions / Mathf.Max(total, 1), factions - 1);
                int within = Mathf.Max(0, i - fStart[faction]);
                float dir = factions > 1 && faction >= factions / 2 ? -1f : 1f;
                Vector3 advanceVec = forward * (_progress * budget * dir);
                Vector3 retreatVec = -forward * dir * retreatStep;

                Vector3 slot = NpcFormationSolver.Slot(spec, within, faction, factions, center, tableRadius, forward, fCount[faction]);
                Vector3 opponent = NpcFormationSolver.FactionAnchor(spec, (faction + 1) % factions, factions,
                                                                   center, forward, tableRadius);

                // 交战距离是水平概念：y 不参与。代理 y=0.9379、锚点 y=1.25，用 3D 距离会把 0.3121 m
                // 垂直差算进去，norm 从 0.62 抬到 3.2，clamp01 一夹 Advance 归零、Hold 被扣、Retreat 躺赢（2026-11-29 修）。
                Vector3 toOpponent = proxy.position - opponent;
                toOpponent.y = 0f;

                var input = new NpcBrainInput
                {
                    distance = toOpponent.magnitude,
                    engageRange = Mathf.Max(spec.engageRange, 0.02f) * tableRadius,
                    holdRange = Mathf.Max(spec.holdRange, 0.01f) * tableRadius,
                    morale = Mathf.Clamp01(1f - spec.moraleDecay * _progress),
                    phase = Mathf.Repeat(i * 0.6180339887f, 1f),
                    hasOpponent = factions > 1 && spec.engageRange > 0f,
                    temperament = spec.TemperamentOf(i),
                    previous = NpcIntent.Hold
                };

                var intent = NpcUtilityBrain.Decide(input);
                Vector3 target = NpcIntentPlacement.OffsetFor(intent, slot, i, advanceVec, retreatVec, jitterRadius, _progress);

                // y 用「接管前局部 y」经父级换算回世界：父级被抬/降时 y 自动跟随。
                // 用原始世界 y 会停在 Bind 时刻的旧值（B1-1 anchor 1.25→0.876 后代理悬空 5 cm）。
                Vector3 localHome = _takeover.OriginalLocalPositionAt(i);
                Vector3 parentPoint = proxy.parent != null ? proxy.parent.TransformPoint(localHome) : localHome;
                Vector3 placed = new Vector3(target.x, parentPoint.y, target.z);
                proxy.position = placed;

                Vector3 face = NpcFormationSolver.Facing(placed, opponent, forward);
                if (face.sqrMagnitude > 1e-8f) proxy.rotation = Quaternion.LookRotation(face, Vector3.up);
            }
        }

        private void ResolveFrame(out Vector3 center, out Vector3 forward)
        {
            var anchor = _tabletop != null ? _tabletop.TabletopAnchor : null;
            center = anchor != null ? anchor.position : transform.position;
            forward = anchor != null ? anchor.forward : transform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 1e-6f) forward = Vector3.forward;
            forward.Normalize();
        }
    }
}
