// 导航重建门控（评审条款 5）：拖动过程中一律不跑完整 BuildNavMesh。
//
// 现存问题：对象被拖动时若每帧重建导航，几百毫秒一次的烘焙会把主线程钉死，
// 而且重建会改写已录制的表演路径。本类只做门控与合并：
//   拖动中 → 只记账（suppressed++），永不烘焙
//   松手后 → settleSeconds 静默期内合并成一次
// 诚实边界：本轮只实现门控 + 合并 + 一次全量重烘；增量更新（NavMeshSurface.UpdateNavMesh）
// 需按项目实际安装的 AI Navigation 版本核对签名后再接，未验证前不写进主链路。
//
// 运动类型也要分开：地面导航 / 自由空间 / 预设轨迹 / 静态，不能把人形 NavMesh 套到飞行与车辆上。

using UnityEngine;

namespace ShotField.SP01
{
    [DisallowMultipleComponent]
    public sealed class Sp01NavigationGate : MonoBehaviour
    {
        public enum MotionKind { GroundNav, FreeSpace, PresetPath, Static }

        [Tooltip("松手后静默多久才允许烘焙（秒）")]
        public float settleSeconds = 0.25f;
        [Tooltip("是否真的执行烘焙；关闭后只做计数，用于桌面侧验证门控逻辑")]
        public bool applyBake = true;

        public bool IsDragging { get; private set; }
        public int Rebuilds { get; private set; }
        public int Suppressed { get; private set; }
        public string LastReason { get; private set; } = "idle";

        bool m_Dirty;
        float m_SinceDirty;

        public void BeginDrag()
        {
            IsDragging = true;
            LastReason = "drag-begin";
        }

        public void EndDrag()
        {
            IsDragging = false;
            m_Dirty = true;
            m_SinceDirty = 0f;
            LastReason = "drag-end";
        }

        /// <summary>任何想重建导航的请求都必须走这里；拖动中直接记账。</summary>
        public bool RequestRebuild(string reason)
        {
            LastReason = reason ?? "unspecified";
            if (IsDragging)
            {
                Suppressed++;
                m_Dirty = true;
                return false;
            }
            m_Dirty = true;
            m_SinceDirty = 0f;
            return true;
        }

        void Update()
        {
            if (!m_Dirty || IsDragging) return;
            m_SinceDirty += Time.deltaTime;
            if (m_SinceDirty < settleSeconds) return;
            FlushNow();
        }

        /// <summary>立即收口挂起的重建（停录前、切尺度前、测试时用）。拖动中调用返回 false。</summary>
        public bool FlushNow()
        {
            if (!m_Dirty || IsDragging) return false;
            m_Dirty = false;
            Rebuilds++;
            if (applyBake) Bake();
            return true;
        }

        void Bake()
        {
            var surface = FindSurface();
            if (surface == null)
            {
                LastReason = "no-surface";
                return;
            }
            surface.BuildNavMesh();
            LastReason = "baked";
        }

        static Unity.AI.Navigation.NavMeshSurface FindSurface()
        {
#if UNITY_2023_1_OR_NEWER
            return Object.FindAnyObjectByType<Unity.AI.Navigation.NavMeshSurface>(FindObjectsInactive.Include);
#else
            return Object.FindObjectOfType<Unity.AI.Navigation.NavMeshSurface>();
#endif
        }

        /// <summary>
        /// 运动类型判定：有 NavigationBlocked 的是静态障碍；演员走地面导航；
        /// 具备 Anchor 且不可导航的是预设轨迹；其余一律自由空间，不强行套人形寻路。
        /// </summary>
        public static MotionKind Classify(Core.SemanticMarker marker)
        {
            if (marker == null) return MotionKind.FreeSpace;
            if (marker.Has(Core.SemanticCapability.NavigationBlocked)) return MotionKind.Static;
            if (marker.kind == Core.SemanticMarker.Kind.ActorPrimary
                || marker.kind == Core.SemanticMarker.Kind.ActorSecondary) return MotionKind.GroundNav;
            if (marker.Has(Core.SemanticCapability.Anchor)) return MotionKind.PresetPath;
            return MotionKind.FreeSpace;
        }
    }
}
