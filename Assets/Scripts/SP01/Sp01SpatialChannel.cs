// Sp01PointerInput 的空间输入通道（partial）。
//
// 设备端（PICO Spatial Engine）不会把空间指针伪装成 Mouse / Android Touch，也不会进
// Touchscreen。官方真实路径是：SpatialInputDevice.Initialize() 把设备注册进 InputSystem，
// 之后直接读该设备的 primary / secondary 两个 SpatialInputControl 的 phase、interactionId、
// currentPosition，再用 SpatialInputSupport.GetTargetObject(id) 拿命中物体。
//
// 曾走过的弯路（不要再回去）：只读 EnhancedTouch.activeTouches —— 空间输入根本不进 Touchscreen，
// activeTouches 永远是 0；只调 GetInputState(Touch) —— 没有 Touch 就无从调用。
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
    public sealed class Sp01SpatialChannel : MonoBehaviour
    {
        [Tooltip("留空自动找同物体的 Sp01PointerInput")]
        public Sp01PointerInput target;

        SpatialInputDevice m_Dev;
        bool m_Ready;
        int m_Interaction = int.MinValue;
        int m_Tick;

        void Awake()
        {
            if (target == null) target = GetComponent<Sp01PointerInput>();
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
        }

        void Update()
        {
            if (!m_Ready) return;

            if (m_Dev == null || !m_Dev.added)
            {
                m_Dev = InputSystem.GetDevice<SpatialInputDevice>();
                if (m_Dev == null) return;
                Debug.Log("[SP01] spatial device attached id=" + m_Dev.deviceId);
            }

            Poll(m_Dev.primary);
            Poll(m_Dev.secondary);
        }

        void Poll(SpatialInputControl c)
        {
            if (c == null) return;

            var phase = c.phase.ReadValue();
            if (phase == TouchPhase.None) return;

            int id = c.interactionId.ReadValue();
            int type = c.type.ReadValue();

            m_Tick++;
            if (m_Tick % 20 == 0)
            {
                Debug.Log("[SP01IP] ctrl=" + c.name + " type=" + type + " phase=" + phase + " id=" + id
                          + " pos=" + c.currentPosition.ReadValue());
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
                    if (target.BeginAt(hit)) m_Interaction = id;
                    break;

                case TouchPhase.Moved:
                case TouchPhase.Stationary:
                    if (id == m_Interaction) target.MoveToWorld(c.currentPosition.ReadValue());
                    break;

                case TouchPhase.Ended:
                case TouchPhase.Canceled:
                    if (id == m_Interaction)
                    {
                        target.EndDrag();
                        m_Interaction = int.MinValue;
                    }
                    break;
            }
        }
    }
}
