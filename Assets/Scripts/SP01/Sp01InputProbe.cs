// 设备端输入探针：把「空间输入事件到底落在哪个 InputDevice 上」打成日志。
//
// 为什么需要它：设备端 EnhancedTouch 的 activeTouches 始终为 0，但官方 SpatialAdapter
// 的 SpatialInputState 本身是一种 InputSystem state —— 事件可能挂在独立 SpatialInputDevice
// 上而不是 Touchscreen 上。此探针只读不写，不参与任何交互逻辑。

using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.EnhancedTouch;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;

namespace ShotField.SP01
{
    public sealed class Sp01InputProbe : MonoBehaviour
    {
        int m_Frame;
        bool m_Dumped;
        int m_LastTouchCount = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            try { ByteDance.PICO.SpatialAdapter.SpatialInputDevice.Initialize(); }
            catch (System.Exception e) { Debug.LogWarning("[SP01IP] Initialize failed: " + e.Message); }
            var go = new GameObject("[Sp01InputProbe]");
            Object.DontDestroyOnLoad(go);
            go.AddComponent<Sp01InputProbe>();
        }

        void Dump()
        {
            var sb = new StringBuilder();
            sb.Append("[SP01IP] devices=").Append(InputSystem.devices.Count);
            int spatialFound = 0;
            for (int i = 0; i < InputSystem.devices.Count; i++)
            {
                var d = InputSystem.devices[i];
                if (d == null) continue;
                if (d is ByteDance.PICO.SpatialAdapter.SpatialInputDevice sid)
                {
                    spatialFound++;
                    sb.Append("\n  SPATIAL[").Append(i).Append("] id=").Append(sid.deviceId)
                      .Append(" layout=").Append(sid.layout)
                      .Append(" enabled=").Append(sid.enabled)
                      .Append(" primary=").Append(sid.primary == null ? "null" : sid.primary.name)
                      .Append(" secondary=").Append(sid.secondary == null ? "null" : sid.secondary.name);
                }
            }
            sb.Append("\n[SP01IP] spatialFound=").Append(spatialFound);
            var ts = Touchscreen.current;
            sb.Append(" touchscreen=").Append(ts == null ? "null" : ts.displayName);
            sb.Append(" activeTouches=").Append(Touch.activeTouches.Count);
            Debug.Log(sb.ToString());
            m_Dumped = true;
        }

        void Update()
        {
            m_Frame++;
            if (!m_Dumped && m_Frame >= 60) Dump();

            int n = Touch.activeTouches.Count;
            if (n != m_LastTouchCount)
            {
                m_LastTouchCount = n;
                if (n > 0)
                {
                    var t = Touch.activeTouches[0];
                    Debug.Log("[SP01IP] touch active n=" + n + " phase=" + t.phase + " pos=" + t.screenPosition);
                }
            }

            // 每 5 秒重打一次设备表，便于捕捉运行期热插拔。
            if (m_Frame % 300 == 0) { m_Dumped = false; }
        }
    }
}
