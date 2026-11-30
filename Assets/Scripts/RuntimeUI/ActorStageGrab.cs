using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 沙盘「抓演员摆位」闭环（第一半：视觉与选中态）。复用 ActorSelection / TabletopDirector
    /// 坐标换算 / ActorNavigator.MoveTo / 两个驱动开关，不另造系统。视觉只用三份共享材质，保 SRP Batcher。
    /// </summary>
    [DefaultExecutionOrder(50)]
    public sealed partial class ActorStageGrab : MonoBehaviour
    {
        [Header("绑定")]
        public TabletopDirector tabletop;

        [Header("尺寸（世界坐标，沙盘尺度）")]
        [Tooltip("柄中心相对演员头顶的高度（规格 3–6 cm，取中值）。")]
        public float handleRiseAboveHead = 0.045f;
        public float handleDiameter = 0.016f;
        public float lineWidth = 0.0015f;
        [Tooltip("脚下光点直径。必须大于代理本体（Capsule 直径 0.05），否则整块被代理盖住 —— 实测 0.028 时像素里看不到任何青色。取 0.075 露出外圈。")]
        public float spotDiameter = 0.12f;
        [Tooltip("沙盘模式下判落点是否在台面内的半径（米，世界坐标）。台面半径约 0.32。")]
        public float sandboxRadius = 0.30f;

        [Header("配色")]
        // 台面被提亮到 L*76 后，靠"更亮"拉不开 ΔL*（代理才 82）。改用色相对比：
        // 台面暖黄 hue≈40°，选中态用高饱和青 hue≈180°，差 140° 远大于 25° 门槛。
        public Color idleColor = new Color(0.20f, 0.92f, 0.95f, 1f);
        public Color legalColor = new Color(0.55f, 0.95f, 0.62f, 1f);
        public Color blockColor = new Color(1.00f, 0.36f, 0.30f, 1f);

        private ActorNavigator _selected;
        private Transform _proxy;               // 沙盘上的代理（TabletopProxy_*）
        private GameObject _handleRoot;         // 柄 + 线 + 光点 的容器
        private Transform _handle, _spot;
        private LineRenderer _line;
        private Material _handleMat, _lineMat, _spotMat;
        private bool _dragging, _rehearsing, _lastLegal = true;
        private Vector3 _rehearseTarget;
        private ActorNavigator _rehearseActor;
        private float _savedStopping = 0.15f;
        private bool _directMove;              // MoveTo 不可用时的直线降级
        private Vector3 _directFrom;
        private float _sampleTimer;
        /// <summary>排演轨迹采样（每 0.2 s 一点，世界坐标，y 归零）。</summary>
        public readonly System.Collections.Generic.List<Vector3> RehearsalSamples = new System.Collections.Generic.List<Vector3>();
        private NpcCrowdDirector _crowd;
        private ActorNpcRoamController _roam;
        private bool _crowdWasOn, _roamWasOn;

        public bool IsDragging => _dragging;
        public bool IsRehearsing => _rehearsing;
        public bool LastDropWasLegal => _lastLegal;
        public Vector3 HandlePosition => _handle != null ? _handle.position : Vector3.zero;
        public Vector3 PreviewPosition => _spot != null ? _spot.position : Vector3.zero;
        public ActorNavigator Selected => _selected;

        /// <summary>柄距「头顶」的实测高度，验收 1 用。</summary>
        public float MeasuredRise
        {
            get
            {
                if (_handle == null || _proxy == null) return -1f;
                return _handle.position.y - ProxyHeadY();
            }
        }

        private void Awake()
        {
            if (tabletop == null) tabletop = FindAnyObjectByType<TabletopDirector>();
            BuildVisuals();
            ActorSelection.Changed += OnSelectionChanged;
            OnSelectionChanged(ActorSelection.Current);
        }

        private void OnDestroy()
        {
            ActorSelection.Changed -= OnSelectionChanged;
            if (_handleMat != null) Destroy(_handleMat);
            if (_lineMat != null) Destroy(_lineMat);
            if (_spotMat != null) Destroy(_spotMat);
        }

        // ---------- 视觉 ----------

        private void OnSelectionChanged(ActorNavigator nav)
        {
            _selected = nav;
            _proxy = FindProxyFor(nav);
            bool show = nav != null && _proxy != null && !_rehearsing;
            if (_handleRoot != null) _handleRoot.SetActive(show);
            if (!show) return;
            ApplyColor(idleColor);
            SyncVisuals();
        }

        /// <summary>沙盘代理按约定命名 TabletopProxy_&lt;actorName&gt;。</summary>
        private Transform FindProxyFor(ActorNavigator nav)
        {
            if (nav == null || tabletop == null || tabletop.tabletopProxyRoot == null) return null;
            string want = "TabletopProxy_" + nav.name;
            foreach (var t in tabletop.tabletopProxyRoot.GetComponentsInChildren<Transform>(true))
                if (t.name == want) return t;
            return null;
        }

        /// <summary>代理脚底的世界 y。注意不能用 _proxy.position.y —— 那是 Capsule 中心，
        /// 实测中心 0.941 / 底 0.891，差 0.05。用中心会把光点埋进代理体内，像素里一点都看不到。</summary>
        private float ProxyFootY()
        {
            if (_proxy == null) return 0f;
            float bottom = _proxy.position.y;
            bool got = false;
            foreach (var r in _proxy.GetComponentsInChildren<Renderer>(true))
            {
                if (!r.enabled) continue;
                if (!got) { bottom = r.bounds.min.y; got = true; }
                else bottom = Mathf.Min(bottom, r.bounds.min.y);
            }
            return bottom;
        }

        /// <summary>代理头顶的世界 y：优先取 renderer 包围盒顶面。</summary>
        private float ProxyHeadY()
        {
            if (_proxy == null) return 0f;
            var rs = _proxy.GetComponentsInChildren<Renderer>(true);
            float top = _proxy.position.y;
            bool got = false;
            foreach (var r in rs)
            {
                if (!r.enabled) continue;
                if (!got) { top = r.bounds.max.y; got = true; }
                else top = Mathf.Max(top, r.bounds.max.y);
            }
            return got ? top : _proxy.position.y;
        }

        private void SyncVisuals()
        {
            if (_proxy == null || _handle == null) return;
            float headY = ProxyHeadY();
            float footY = ProxyFootY();
            var p = _proxy.position;

            float hy = _dragging ? _dragHandleY : headY + handleRiseAboveHead;
            _handle.position = new Vector3(p.x, hy, p.z);

            // 光点必须压在台面顶面之上：实测代理胶囊底 0.891 而 Table_Inset 顶 0.900，
            // 代理本身沉进台面 9 mm，光点若跟着「脚底」走会被台面整块盖住（只剩 2–3 个像素露青）。
            // 抬高 1 cm 后俯视投影不变（俯视不看高度），视觉上仍贴着脚。
            _spot.position = new Vector3(p.x, footY + 0.010f, p.z);

            if (_line != null)
            {
                _line.SetPosition(0, _handle.position);
                _line.SetPosition(1, new Vector3(_spot.position.x, _spot.position.y + 0.002f, _spot.position.z));
            }
        }

        private void ApplyColor(Color c)
        {
            if (_handleMat != null) _handleMat.SetColor("_BaseColor", c);
            if (_lineMat != null) _lineMat.SetColor("_BaseColor", c);
            if (_spotMat != null)
            {
                _spotMat.SetColor("_BaseColor", c);
                if (_spotMat.HasProperty("_Color")) _spotMat.SetColor("_Color", c);
            }
        }

        private void LateUpdate()
        {
            if (_rehearsing) { StepRehearsal(); return; }
            if (_proxy == null || _handle == null) return;
            SyncVisuals();
        }
    }
}
