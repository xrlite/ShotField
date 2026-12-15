// 设备端运行时网格。
//
// 后端只给「导出过的预制体」带网格，运行时 new 出来的 MeshFilter 没有网格（沙盘台面、默认道具、
// 占位方块在设备上都是隐形的）。SyncMesh 是 SDK 的公开入口，但要求实体已登记——父级 tracker 收到
// 新子物体后才建实体——所以挂个组件等登记完再推一次。
// 边界：只推网格，不改材质、不碰业务状态。

using ByteDance.PICO.SpatialAdapter;
using UnityEngine;

namespace ShotField.SP01
{
    internal sealed class Sp01DeviceMesh : MonoBehaviour
    {
        MeshFilter m_Filter;
        int m_Wait = 300;

        public static void Attach(GameObject go)
        {
            if (!Application.isMobilePlatform || go == null) return;
            var filter = go.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null) return;
            var bridge = go.GetComponent<Sp01DeviceMesh>();
            if (bridge == null) bridge = go.AddComponent<Sp01DeviceMesh>();
            bridge.m_Filter = filter;
            bridge.m_Wait = 300;
        }

        void LateUpdate()
        {
            if (m_Wait <= 0 || m_Filter == null) return;
            m_Wait--;
            // 没登记就补登记：早于 SDK 建出来的物体不会再被 tracker 补登记，等也等不到。
            if (!Sp01DeviceRegister.Ensure(gameObject)) return;
            var rt = SpatialAdapterRuntime.Instance;
            if (rt == null) return;
            rt.SyncMesh(m_Filter, VertexAttributeFlags.POSITION | VertexAttributeFlags.NORMAL | VertexAttributeFlags.UV0);
            m_Wait = 0;
        }
    }
}
