// Sp01PointerInput 的空间输入通道（partial）。
//
// 设备端（PICO Spatial Engine）不会把空间指针伪装成 Mouse / Android Touch，也不会进
// Touchscreen。官方真实路径是：SpatialInputDevice.Initialize() 把设备注册进 InputSystem，
// 之后直接读该设备的 primary / secondary 两个 SpatialInputControl 的 phase、interactionId、
// currentPosition，再用 SpatialInputSupport.GetTargetObject(id) 拿命中物体。
//
// 曾走过的弯路（不要再回去）：只读 EnhancedTouch.activeTouches —— 空间输入根本不进 Touchscreen，
// activeTouches 永远是 0；只调 GetInputState(Touch) —— 没有 Touch 就无从调用。
// 另一条弯路：注入坐标打在空间空处不会产生任何交互，必须先截图定位物体再注入。
//
// 边界：只做「取事件 → 转给 Sp01PointerInput 的选中/移动/落盘」，不改世界、不写盘。

using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.EnhancedTouch;
using ByteDance.PICO.SpatialAdapter;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace ShotField.SP01
{
    [DefaultExecutionOrder(-15)]
    [DisallowMultipleComponent]
    public sealed partial class Sp01SpatialChannel : MonoBehaviour
    {
        [Tooltip("留空自动找同物体的 Sp01PointerInput")]
        public Sp01PointerInput target;
        [Tooltip("位移超过这个距离（米）才算拖动，否则按「点一下」处理，不落盘")]
        public float dragThreshold = 0.01f;
        [Tooltip("进场景时把上一次的 A/B 机位从护照读回来（冷启动继续编辑）")]
        public bool restoreCamerasOnStart = true;

        public event System.Action<bool> ToggleScaleRequested;
        public string LastFeedback;
        /// <summary>是否有活跃空间指针按下：工具条与审片条在点击期间冻结位姿防抖偏移。</summary>
        public bool IsPointerActive => m_Interaction != int.MinValue;
        /// <summary>最近一次点中热区的命中点（世界坐标）：进度轨靠它「点哪到哪」。</summary>
        public Vector3 LastTapPoint { get; set; }
        GameObject m_TapTarget;
        Sp01StatusLine m_StatusLine;
        [UnityEngine.SerializeField] ByteDance.PICO.SpatialAdapter.Component.SpatialAdapterNativeText m_Feedback;
        // 回执双写：空间原生文本（要 SpatialAdapter 注册）+ 世界空间 TMP 兜底行（URP 直接画）。
        // 编辑器里 native text 一直报 not registered，设备端是否注册未验证，所以兜底这一路不能省。
        public string FeedbackText { set { LastFeedback = value; if (m_Feedback != null) m_Feedback.Text = value; if (m_StatusLine != null) m_StatusLine.SetText(value); Debug.Log("[SP01] feedback " + value); } }
        SpatialInputDevice m_Dev;
        bool m_Ready;
        int m_Interaction = int.MinValue;
        Vector3 m_StartPos;
        bool m_Moved;
        int m_Tick;
        TouchPhase m_LastPrimary = TouchPhase.None;
        TouchPhase m_LastSecondary = TouchPhase.None;

        void Awake()
        {
            if (target == null) target = GetComponent<Sp01PointerInput>();
            EnsureStatusLine();
        }

        /// <summary>取或建回执行。挂在场景根、不随 Stage 缩放，缩到 1:1 也不会被放大成一面墙。</summary>
        void EnsureStatusLine()
        {
            m_StatusLine = FindAnyObjectByType<Sp01StatusLine>();
            if (m_StatusLine != null) return;
            var go = new GameObject("Sp01StatusLine");
            m_StatusLine = go.AddComponent<Sp01StatusLine>();
        }

        void Start()
        {
            // 冷启动：ShotRig / Director / 演员都已在各自 Awake 里就位，这里读回上一次的 A/B。
            if (restoreCamerasOnStart) RestoreCamerasOnStart();
        }

        void OnEnable()
        {
            EnhancedTouchSupport.Enable();
            try { SpatialInputDevice.Initialize(); }
            catch (System.Exception e) { Debug.LogWarning("[SP01] SpatialInputDevice.Initialize failed: " + e.Message); }
            m_Dev = InputSystem.GetDevice<SpatialInputDevice>();
            m_Ready = true;
            Debug.Log("[SP01] spatial channel ready dev=" + (m_Dev == null ? "null" : m_Dev.deviceId.ToString()));
        }

        void OnDisable()
        {
            m_Ready = false;
            EnhancedTouchSupport.Disable();
            CancelInteraction();
        }

        void CancelInteraction()
        {
            if (m_Interaction != int.MinValue && target != null) target.CancelDrag();
            if (m_TapTarget) m_TapTarget.GetComponentInParent<Sp01ControlDrag>()?.Cancel();
            m_Interaction = int.MinValue;
            m_TapTarget = null;
            m_Moved = false;
            m_StartPos = Vector3.zero;
            m_LastPrimary = TouchPhase.None;
            m_LastSecondary = TouchPhase.None;
        }

        // 按钮动作（拍/停/看/存/A/B/近/撤）与冷启动回读都在 Sp01SpatialChannel.Actions.cs，
        // 本文件只留输入设备轮询，避免越过 200 行红线。


        /// <summary>切 Full Space / Shared Space 后清理悬空交互并重新绑定空间输入设备，避免窗口容器重建导致设备句柄失效。</summary>
        public void RearmInputAfterWindowSwitch()
        {
            CancelInteraction();
            if (!isActiveAndEnabled) return;
            try { SpatialInputDevice.Initialize(); }
            catch (System.Exception e) { Debug.LogWarning("[SP01] rearm input failed: " + e.Message); }
            m_Dev = InputSystem.GetDevice<SpatialInputDevice>();
            m_Ready = true;
            if (m_Dev != null)
            {
                if (m_Dev.primary != null && m_Dev.primary.phase.ReadValue() == TouchPhase.Began)
                    m_LastPrimary = TouchPhase.Began;
                if (m_Dev.secondary != null && m_Dev.secondary.phase.ReadValue() == TouchPhase.Began)
                    m_LastSecondary = TouchPhase.Began;
            }
            if (Application.isMobilePlatform)
                Debug.Log("[SP01] spatial input rearmed dev=" + (m_Dev == null ? "null" : m_Dev.deviceId.ToString()));
        }

        void Update()
        {
            if (!m_Ready) return;

            if (m_Dev == null || !m_Dev.added)
            {
                CancelInteraction();
                m_Dev = InputSystem.GetDevice<SpatialInputDevice>();
                if (m_Dev == null) return;
                Debug.Log("[SP01] spatial device attached id=" + m_Dev.deviceId);
            }

            Poll(m_Dev.primary, ref m_LastPrimary);
            Poll(m_Dev.secondary, ref m_LastSecondary);
        }

        static bool IsCmd(Sp01Piece p) => p != null && p.pieceId != null &&
            (p.pieceId.StartsWith("ACT_") || p.pieceId.StartsWith("TRK_") || p.pieceId.StartsWith("WIN_"));

        static bool TrySeek(GameObject go, TouchPhase phase, Vector3 pos)
        {
            var p = go != null ? go.GetComponentInParent<Sp01Piece>() : null;
            if (p && p.TryGetComponent<Sp01ControlDrag>(out var drag))
            {
                drag.Feed(phase, pos);
                return true;
            }
            return p != null && p.pieceId == "ACT_SEEKBAR"
                && (FindAnyObjectByType<Sp01TimelinePanel>()?.TrySpatialSeek(phase, pos) ?? false);
        }

        void Poll(SpatialInputControl c, ref TouchPhase last)
        {
            if (c == null) return;
            var phase = c.phase.ReadValue();
            if (phase == TouchPhase.None) { last = TouchPhase.None; return; }
            bool entered = phase != last;
            last = phase;
            if ((phase == TouchPhase.Began || phase == TouchPhase.Ended || phase == TouchPhase.Canceled) && !entered) return;
            if (phase == TouchPhase.Began && m_TapTarget && m_TapTarget.GetComponentInParent<Sp01ControlDrag>()) return;
            if (c == m_Dev.secondary && phase == TouchPhase.Began && entered && ToggleScaleRequested != null)
            {
                ToggleScaleRequested.Invoke(true);
                return;
            }
            int id = c.interactionId.ReadValue();
            int type = c.type.ReadValue();
            Vector3 pos = c.currentPosition.ReadValue();
            if (entered || (++m_Tick % 20 == 0))
                Debug.Log($"[SP01IP] ctrl={c.name} type={type} phase={phase} id={id} pos={pos}");
            if (target == null) return;
            switch (phase)
            {
                case TouchPhase.Began:
                    if (!target.spatialDriven) { target.spatialDriven = true; Debug.Log("[SP01] spatial channel engaged"); }
                    var hit = SpatialInputSupport.GetTargetObject(id);
                    Debug.Log($"[SP01] began id={id} type={type} hit={(hit == null ? "null" : hit.name)}");
                    var tapPiece = hit != null ? hit.GetComponentInParent<Sp01Piece>() : null;
                    if (IsCmd(tapPiece)) { m_TapTarget = hit; m_Interaction = id; m_StartPos = pos; m_Moved = false; TrySeek(hit, phase, pos); break; }
                    if (target.BeginAt(hit)) { m_Interaction = id; m_StartPos = pos; m_Moved = false; break; }
                    if (target.HandleWorldHit(hit, pos)) { m_Interaction = id; m_StartPos = pos; m_Moved = false; }
                    break;
                case TouchPhase.Moved:
                case TouchPhase.Stationary:
                    if (id != m_Interaction) break;
                    if (m_TapTarget != null)
                    {
                        // 素材库条目：移动超过阈值就转成「拖出」——在指针处生成预览件，交给输入层拖动。
                        var lp = m_TapTarget.GetComponentInParent<Sp01Piece>();
                        if (lp != null && lp.pieceId.StartsWith("ACT_ASSET_") && Vector3.Distance(pos, m_StartPos) > dragThreshold)
                        {
                            var panel = FindAnyObjectByType<Sp01AssetPanel>();
                            var item = panel != null ? panel.SpawnForDragAtWorld(lp.pieceId, pos) : null;
                            m_TapTarget = null;
                            if (item != null) { target.BeginAt(item.gameObject); m_Moved = true; }
                        }
                        else TrySeek(m_TapTarget, TouchPhase.Moved, pos);
                        break;
                    }
                    if (!m_Moved && Vector3.Distance(pos, m_StartPos) > dragThreshold) m_Moved = true;
                    if (m_Moved) target.MoveToWorld(pos);
                    break;
                case TouchPhase.Ended:
                case TouchPhase.Canceled:
                    if (id != m_Interaction) break;
                    if (m_TapTarget != null)
                    {
                        if (!TrySeek(m_TapTarget, phase, pos) && phase == TouchPhase.Ended)
                        {
                            var ap = m_TapTarget.GetComponentInParent<Sp01Piece>();
                            if (ap != null) { LastTapPoint = pos; HandleActionTap(ap.pieceId); }
                        }
                        m_TapTarget = null; m_Interaction = int.MinValue; break;
                    }
                    if (phase == TouchPhase.Ended && m_Moved) target.EndDrag();
                    else
                    {
                        if (phase == TouchPhase.Ended && !m_Moved && target.Current != null)
                        {
                            V5.V5CoastalIslandCase.OnPieceTapped(target.Current);
                            V5.V5AtollJellyCase.OnPieceTapped(target.Current);
                        }
                        target.CancelDrag();
                    }
                    m_Interaction = int.MinValue;
                    break;
            }
        }
    }
}
