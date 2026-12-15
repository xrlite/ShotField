// 设备端启动兜底。
//
// SDK 就绪之前建出来的材质实例登记不上（Register 会排队），运行期早于它建出来的物体也不会被 tracker 补登记。
// 这里在设备上常驻一个空组件：每帧把排队的材质补登记一次，并在冷启动 4 秒后打一份登记体检，
// 用来判断「界面上没出来」到底是摆放问题、登记问题还是后端问题。
// 边界：只补登记与打日志，不碰任何业务状态；桌面端完全不生成。

using UnityEngine;

namespace ShotField.SP01
{
    internal sealed class Sp01DeviceBoot : MonoBehaviour
    {
        static Sp01DeviceBoot s_Instance;
        float m_Timer = 4f;
        bool m_Dumped;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Spawn()
        {
            if (!Application.isMobilePlatform || s_Instance != null) return;
            var go = new GameObject("[Sp01DeviceBoot]");
            DontDestroyOnLoad(go);
            s_Instance = go.AddComponent<Sp01DeviceBoot>();
        }

        void Update()
        {
            Sp01DeviceMaterial.Retry();
            Sp01DeviceLights.Sweep();
            if (m_Dumped) return;
            m_Timer -= Time.unscaledDeltaTime;
            if (m_Timer > 0f) return;
            m_Dumped = true;
            Sp01DeviceDiag.Summary();
        }
    }
}
