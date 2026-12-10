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
        GameObject m_TapTarget;
        [UnityEngine.SerializeField] ByteDance.PICO.SpatialAdapter.Component.SpatialAdapterNativeText m_Feedback;
        public string FeedbackText { set { LastFeedback = value; if (m_Feedback != null) m_Feedback.Text = value; Debug.Log("[SP01] feedback " + value); } }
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
            m_Interaction = int.MinValue;
            m_TapTarget = null;
            m_LastPrimary = TouchPhase.None;
            m_LastSecondary = TouchPhase.None;
        }

        // 按钮动作（拍/停/看/存/A/B/近/撤）与冷启动回读都在 Sp01SpatialChannel.Actions.cs，
        // 本文件只留输入设备轮询，避免越过 200 行红线。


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

        void Poll(SpatialInputControl c, ref TouchPhase last)
        {
            if (c == null) return;

            var phase = c.phase.ReadValue();
            if (phase == TouchPhase.None) { last = TouchPhase.None; return; }

            // 设备会把 Began / Ended 保持若干帧甚至一直保持，只有「刚进入这个阶段」才消费一次。
            bool entered = phase != last;
            last = phase;
            bool isEdge = phase == TouchPhase.Began || phase == TouchPhase.Ended || phase == TouchPhase.Canceled;
            if (isEdge && !entered) return;
            if (c == m_Dev.secondary && phase == TouchPhase.Began && entered) ToggleScaleRequested?.Invoke(true);

            int id = c.interactionId.ReadValue();
            int type = c.type.ReadValue();
            Vector3 pos = c.currentPosition.ReadValue();

            m_Tick++;
            if (entered || m_Tick % 20 == 0)
            {
                Debug.Log("[SP01IP] ctrl=" + c.name + " type=" + type + " phase=" + phase + " id=" + id + " pos=" + pos);
            }

            if (target == null) return;

            switch (phase)
            {
                case TouchPhase.Began:
                    if (!target.spatialDriven)
                    {
                        target.spatialDriven = true;
                        Debug.Log("[SP01] spatial channel engaged");
                    }
                    var hit = SpatialInputSupport.GetTargetObject(id);
                    Debug.Log("[SP01] began id=" + id + " type=" + type + " hit=" + (hit == null ? "null" : hit.name));
                    var tapPiece = hit != null ? hit.GetComponentInParent<Sp01Piece>() : null;
                    if (tapPiece != null && tapPiece.pieceId.StartsWith("ACT_"))
                    {
                        m_TapTarget = hit; m_Interaction = id; m_StartPos = pos; m_Moved = false; break;
                    }
                    if (target.BeginAt(hit))
                    {
                        m_Interaction = id;
                        m_StartPos = pos;
                        m_Moved = false;
                    }
                    break;

                case TouchPhase.Moved:
                case TouchPhase.Stationary:
                    if (id != m_Interaction) break;
                    if (m_TapTarget != null) break;
                    if (!m_Moved && Vector3.Distance(pos, m_StartPos) > dragThreshold) m_Moved = true;
                    if (m_Moved) target.MoveToWorld(pos);
                    break;

                case TouchPhase.Ended:
                    if (id != m_Interaction) break;
                    if (m_TapTarget != null)
                    {
                        var actionPiece = m_TapTarget.GetComponentInParent<Sp01Piece>();
                        if (actionPiece != null) HandleActionTap(actionPiece.pieceId);
                        m_TapTarget = null; m_Interaction = int.MinValue; break;
                    }
                    if (m_Moved) target.EndDrag();
                    else target.CancelDrag();
                    Debug.Log("[SP01] end id=" + id + " moved=" + m_Moved);
                    m_Interaction = int.MinValue;
                    break;

                case TouchPhase.Canceled:
                    if (id != m_Interaction) break;
                    target.CancelDrag();
                    Debug.Log("[SP01] canceled id=" + id);
                    m_Interaction = int.MinValue;
                    break;
            }
        }
    }
}
