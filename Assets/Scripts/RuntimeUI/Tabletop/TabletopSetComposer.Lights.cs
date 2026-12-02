using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 主题环境光：切底座套件时同步主光/桌面暖光/环境光与大厅两盏装饰灯。
    /// 硬约束（12-01 主理人裁决）：**不硬编码基线值，启动时快照**；Interior/Street/Neutral 一律从缓存还原，
    /// 不进插值累加，避免来回切套件时漂移。摄影棚布光区 STUDIO_Lights/STL_* 与 STUDIO_Lighting_v05/LGT_STU_*
    /// 一律不碰（不在沙盘视野，改了会把大厅氛围带偏）。
    /// </summary>
    public sealed partial class TabletopSetComposer
    {
        private const float ThemeFade = 0.25f;   // 0.25 s 渐变；瞬跳会被读成"闪一下"

        // 规格名 → 场景实对象（映射由主理人按层级核对给出，别改名字）
        private const string KeyPath = "SC01_Blockout/WindowMoonlight";
        private const string WarmPath = "SC01_Blockout/TableWarmLight";
        private const string HallFillPath = "[WarmHall]/WarmFill_Arch";
        private const string HallTopPath = "[WarmHall]/KeyLight_Top";

        private Light _key, _warm, _fill, _top;
        private Color _keyColor0, _warmColor0, _ambient0;
        private Color _fillColor0, _topColor0;
        private float _keyInt0, _warmInt0, _fillInt0, _topInt0;
        private bool _snapshot;

        private Color _keyColorT, _warmColorT, _ambientT;
        private Color _fillColorT, _topColorT;
        private float _keyIntT, _warmIntT, _fillIntT, _topIntT;
        private TabletopScope _themeScope = (TabletopScope)(-1);

        private static readonly Color SpaceKey = new Color32(184, 194, 209, 255);  // #B8C2D1
        private static readonly Color SpaceWarm = new Color32(220, 228, 238, 255); // #DCE4EE
        private static readonly Color SpaceAmb = new Color32(42, 48, 56, 255);     // #2A3038
        // 主因修复（2026-12-01 美术）：fill / top 两盏灯的颜色以前**从来没被改过**，
        // 冷白 warm 上面盖着两盏原色暖光 → 三层暖叠加成焦糖色。Space 给冷灰（饱和度 ≤12%，不蓝）。
        private static readonly Color SpaceFill = new Color32(159, 176, 196, 255);  // #9FB0C4
        private static readonly Color SpaceTopColor = new Color32(199, 211, 224, 255); // #C7D3E0
        private static readonly Color CloudKey = new Color32(255, 230, 188, 255);  // #FFE6BC
        private static readonly Color CloudWarm = new Color32(255, 243, 224, 255); // #FFF3E0
        private static readonly Color CloudAmb = new Color32(58, 52, 44, 255);     // #3A342C
        private static readonly Color CloudFill = new Color32(232, 199, 154, 255);  // #E8C79A
        private static readonly Color CloudTopColor = new Color32(255, 217, 168, 255); // #FFD9A8

        /// <summary>首次调用时抓一次基线；之后每次切态只改目标值。</summary>
        private void SnapshotLightsOnce()
        {
            if (_snapshot) return;
            _key = FindLight(KeyPath);
            _warm = FindLight(WarmPath);
            _fill = FindLight(HallFillPath);
            _top = FindLight(HallTopPath);
            if (_key != null) { _keyColor0 = _key.color; _keyInt0 = _key.intensity; }
            if (_warm != null) { _warmColor0 = _warm.color; _warmInt0 = _warm.intensity; }
            if (_fill != null) { _fillInt0 = _fill.intensity; _fillColor0 = _fill.color; }
            if (_top != null) { _topInt0 = _top.intensity; _topColor0 = _top.color; }
            _ambient0 = RenderSettings.ambientLight;
            _keyColorT = _keyColor0; _warmColorT = _warmColor0; _ambientT = _ambient0;
            _fillColorT = _fillColor0; _topColorT = _topColor0;
            _keyIntT = _keyInt0; _warmIntT = _warmInt0; _fillIntT = _fillInt0; _topIntT = _topInt0;
            _snapshot = true;
            // 美术要的真实基线（他手上没有，只能给乘数）；以后别再靠猜绝对值。
            Debug.Log($"[ScopeBase] key={_keyInt0:F4} warm={_warmInt0:F4} fill={_fillInt0:F4} top={_topInt0:F4} " +
                      $"ambient={_ambient0.r:F3},{_ambient0.g:F3},{_ambient0.b:F3} " +
                      $"lights key={(_key != null ? _key.name : "missing")} warm={(_warm != null ? _warm.name : "missing")} " +
                      $"fill={(_fill != null ? _fill.name : "missing")} top={(_top != null ? _top.name : "missing")} " +
                      $"ambientMode={RenderSettings.ambientMode} fillColor={_fillColor0.r:F3},{_fillColor0.g:F3},{_fillColor0.b:F3} " +
                      $"topColor={_topColor0.r:F3},{_topColor0.g:F3},{_topColor0.b:F3}");
        }

        private static Light FindLight(string path)
        {
            var go = GameObject.Find(path);
            return go != null ? go.GetComponent<Light>() : null;
        }

        /// <summary>切态时设定光照目标（Interior/Street/Neutral 走缓存还原，逐字回到基线）。</summary>
        private void ApplyTheme(TabletopScope scope)
        {
            SnapshotLightsOnce();
            if (_themeScope == scope) return;
            _themeScope = scope;
            switch (scope)
            {
                case TabletopScope.Space:
                    // 12-01 美术改口径：强度一律「基线 × 乘数」，不再写绝对值（绝对值在别人机器上会全黑/全白）。
                    _keyColorT = SpaceKey; _keyIntT = Scaled(_keyInt0, 0.85f, "key/Space");
                    _warmColorT = SpaceWarm; _warmIntT = Scaled(_warmInt0, 0.45f, "warm/Space");
                    _ambientT = SpaceAmb * 0.60f;
                    _fillIntT = Scaled(_fillInt0, 0.35f, "fill/Space");
                    _fillColorT = SpaceFill;
                    _topColorT = SpaceTopColor;
                    // 2026-12-01 主理人裁决一：top ×0.30 → ×0.22（实测 ×0.30 时下带 P95=254.2 必不过，
                    // ×0.22 时 227.3 / ≥250 占 0.00%）。美术那条"不低于 ×0.30"的经验下限同步放宽到 ×0.22。
                    _topIntT = Scaled(_topInt0, 0.22f, "top/Space");
                    break;
                case TabletopScope.Cloud:
                    _keyColorT = CloudKey; _keyIntT = Scaled(_keyInt0, 2.40f, "key/Cloud");
                    // 云海一步回退（不预设触发，只留档）：若实拍发现白云整片糊白（灰度 P95≈255），
                    // 只把这一项从 ×0.55 降到 ×0.40，其余一律不动。
                    _warmColorT = CloudWarm; _warmIntT = Scaled(_warmInt0, 0.55f, "warm/Cloud");
                    _ambientT = CloudAmb * 0.55f;
                    _fillIntT = Scaled(_fillInt0, 0.30f, "fill/Cloud");
                    _fillColorT = CloudFill;
                    _topColorT = CloudTopColor;
                    // 2026-12-01 裁决：Cloud 也取 ×0.22（实测 ×0.35→248.5 / ×0.28→246.6 / ×0.22→233.5 才达标）。
                    // 副作用已配套处理：两片云各挂独立材质、自发光 ×0.10，保证"云海水平亮带"这个认脸形不消失。
                    _topIntT = Scaled(_topInt0, 0.22f, "top/Cloud");
                    break;
                default:                                    // Interior / Street / Neutral
                    _keyColorT = _keyColor0; _keyIntT = _keyInt0;
                    _warmColorT = _warmColor0; _warmIntT = _warmInt0;
                    _ambientT = _ambient0;
                    _fillColorT = _fillColor0; _topColorT = _topColor0;
                    _fillIntT = _fillInt0; _topIntT = _topInt0;
                    break;
            }
            Debug.Log($"[Scope] scope={scope} key={(_key != null ? _key.name : "missing")}@{_keyIntT:F2} " +
                      $"warm={(_warm != null ? _warm.name : "missing")}@{_warmIntT:F2} " +
                      $"ambient={_ambientT.r:F3},{_ambientT.g:F3},{_ambientT.b:F3}");
        }

        /// <summary>每帧朝目标逼近；MoveTowards 保证最终**逐字**落到目标（不会留 0.0001 的尾巴）。</summary>
        private void Update()
        {
            if (!_snapshot) return;
            float step = Time.deltaTime / Mathf.Max(0.01f, ThemeFade);
            if (_key != null)
            {
                _key.color = MoveColor(_key.color, _keyColorT, step);
                _key.intensity = Mathf.MoveTowards(_key.intensity, _keyIntT, step * Mathf.Max(1f, Mathf.Abs(_keyIntT - _keyInt0)));
            }
            if (_warm != null)
            {
                _warm.color = MoveColor(_warm.color, _warmColorT, step);
                _warm.intensity = Mathf.MoveTowards(_warm.intensity, _warmIntT, step * Mathf.Max(1f, Mathf.Abs(_warmIntT - _warmInt0)));
            }
            if (_fill != null)
            {
                _fill.color = MoveColor(_fill.color, _fillColorT, step);
                _fill.intensity = Mathf.MoveTowards(_fill.intensity, _fillIntT, step * Mathf.Max(1f, _fillInt0));
            }
            if (_top != null)
            {
                _top.color = MoveColor(_top.color, _topColorT, step);
                _top.intensity = Mathf.MoveTowards(_top.intensity, _topIntT, step * Mathf.Max(1f, _topInt0));
            }
            RenderSettings.ambientLight = MoveColor(RenderSettings.ambientLight, _ambientT, step);
        }

        private static Color MoveColor(Color a, Color b, float t) => new Color(
            Mathf.MoveTowards(a.r, b.r, t), Mathf.MoveTowards(a.g, b.g, t),
            Mathf.MoveTowards(a.b, b.b, t), Mathf.MoveTowards(a.a, b.a, t));

        private const float MinLightFactor = 0.22f;

        /// <summary>
        /// 相对基线取乘数（美术 12-01 口径：改乘数、不改绝对值）。
        /// 硬约束：任何一盏不得低于 ×0.30 —— 低于则钳到下限并告警，绝不允许把灯压死。
        /// </summary>
        private static float Scaled(float baseline, float factor, string tag)
        {
            if (factor < MinLightFactor)
            {
                Debug.LogWarning($"[ScopeLight] {tag} 乘数 {factor:F2} 低于下限 {MinLightFactor:F2}，已钳到下限");
                factor = MinLightFactor;
            }
            return baseline * factor;
        }

        /// <summary>回读用：当前实际值与 Init 缓存是否逐字相等。</summary>
        public string ThemedLightProbe()
        {
            if (!_snapshot) return "not-snapshot";
            bool keySame = _key == null || (_key.color == _keyColor0 && Mathf.Approximately(_key.intensity, _keyInt0));
            bool warmSame = _warm == null || (_warm.color == _warmColor0 && Mathf.Approximately(_warm.intensity, _warmInt0));
            bool ambSame = RenderSettings.ambientLight == _ambient0;
            bool fillSame = _fill == null || Mathf.Approximately(_fill.intensity, _fillInt0);
            bool topSame = _top == null || Mathf.Approximately(_top.intensity, _topInt0);
            return $"scope={_themeScope} keySame={keySame} warmSame={warmSame} ambientSame={ambSame} " +
                   $"fillSame={fillSame} topSame={topSame} " +
                   $"keyI={(_key != null ? _key.intensity : -1f):F4}/{_keyInt0:F4} warmI={(_warm != null ? _warm.intensity : -1f):F4}/{_warmInt0:F4} " +
                   $"amb={RenderSettings.ambientLight.r:F4},{RenderSettings.ambientLight.g:F4},{RenderSettings.ambientLight.b:F4} " +
                   $"amb0={_ambient0.r:F4},{_ambient0.g:F4},{_ambient0.b:F4}";
        }
    }
}
