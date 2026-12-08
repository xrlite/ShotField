using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Inputs;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// P5 运行时的零配置装配入口。
    ///
    /// 解决的问题：P5 新增的四个组件都需要在场景里挂载并连线，但当前环境
    /// Unity 编译管线阻塞，无法开编辑器拖引用。本类在 Play 开始时按需补齐，
    /// 使框架可以被直接观察与验证，而不是停在"代码写了但没挂"的状态。
    ///
    /// 为什么用 <see cref="RuntimeInitializeOnLoadMethodAttribute"/> 而不是场景挂载：
    /// 1. 只在运行时生效，**完全不写场景**，不会产生 .unity 变更与合并冲突；
    /// 2. 幂等：场景里已有该组件时跳过，人工调过的参数不会被覆盖；
    /// 3. 换场景/换宿主对象都不需要重新装配。
    ///
    /// 装配位置选在 TabletopDirector 所在对象下，因为它已经是沙盘/片场的既有中枢，
    /// 新组件挂在它旁边符合"按数据归属挂载"的既有习惯，不新建平行根节点。
    /// </summary>
    public static class P5RuntimeBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (ShotField.Core.SpatialSceneGate.IsSpatialScene()) return;
            EditorCameraFallback.Ensure();
            // P0-2：ACTION_SEND 接收器过去只被 Editor 的 PlatformServicesVerifier 临时 new 出来，
            // 运行场景里从未存在，外部剧本永远进不来（2026-12-04 Editor Run 实测 receiver=False）。
            // 这里补挂，且幂等：已有实例就跳过。
            if (Object.FindAnyObjectByType<ExternalScriptReceiver>(FindObjectsInactive.Include) == null)
                new GameObject("ExternalScriptReceiver").AddComponent<ExternalScriptReceiver>();
            var director = Object.FindAnyObjectByType<TabletopDirector>();
            if (director == null)
            {
                Debug.LogWarning("[P5RuntimeBootstrap] 场景里没有 TabletopDirector，" +
                                 "P5 组件未装配（沙盘/片场功能不可用）。");
                return;
            }

            var host = director.gameObject;

            // 2026-12-04：旧工作台画布 1140×860 @0.0018 = 2.05×1.55m，是「面板墙」的来源。
            // 但同一个对象上还挂着 TabletopDirector / SpatialWorkbench / DirectorTimeline /
            // VideoRecorderController —— 整对象 SetActive(false) 会把导演台数据中枢一起关掉，
            // 实测 bench=None、director=None，拍摄/时间轴/导出全部不可用。
            // 正确做法：保留 GameObject 激活以维持组件生命，只关渲染与射线。
            var legacyWorkbench = GameObject.Find("Spatial_Workbench_Canvas");
            if (legacyWorkbench != null) SuppressLegacyWorkbenchVisuals(legacyWorkbench);

            Ensure<TabletopSetComposer>(host);
            var budget = Ensure<TabletopActorBudget>(host);
            if (budget.tabletop == null) budget.tabletop = director;

            Ensure<BlockPanelRegistry>(host);
            Ensure<ViewHeightCalibration>(host);
            Ensure<StudioFadeTransition>(host);
            var network = Ensure<NetworkSessionController>(host);
            var networkPanel = Ensure<VrNetworkPanel>(host);
            networkPanel.Bind(network);
            if (networkPanel.headAnchor == null && Camera.main != null) networkPanel.headAnchor = Camera.main.transform;
            Ensure<ThreeCardWorkspace>(host);
#if UNITY_EDITOR
            // 非 XR 的 Editor Play 没有手势子系统，XRI 会逐帧刷 warning；
            // 只在编辑器且无设备时停用输入模态管理，真机与 Device Simulator 不受影响。
            if (!UnityEngine.XR.XRSettings.isDeviceActive)
            {
                foreach (var modality in Object.FindObjectsByType<XRInputModalityManager>(
                    FindObjectsInactive.Include))
                    modality.enabled = false;
            }
#endif

            Debug.Log("[P5RuntimeBootstrap] 已装配：ActorBudget / BlockPanelRegistry / " +
                      "ViewHeightCalibration / StudioFadeTransition / NetworkSession / VrNetworkPanel / ThreeCardWorkspace。");
        }

        /// <summary>没有就挂一个，有就返回现有的；不覆盖任何已填字段。</summary>
        private static T Ensure<T>(GameObject host) where T : Component
        {
            var existing = host.GetComponent<T>();
            if (existing != null) return existing;
            return host.AddComponent<T>();
        }

        /// <summary>
        /// 只关旧工作台的可见性与射线，不动 GameObject.activeSelf。
        /// 该对象是导演台中枢的宿主，关对象等于把 TabletopDirector / SpatialWorkbench /
        /// DirectorTimeline / VideoRecorderController 一起停掉。
        /// </summary>
        private static void SuppressLegacyWorkbenchVisuals(GameObject root)
        {
            foreach (var canvas in root.GetComponentsInChildren<Canvas>(true))
            {
                if (canvas == null) continue;
                canvas.enabled = false;
            }
            foreach (var raycaster in root.GetComponentsInChildren<UnityEngine.UI.GraphicRaycaster>(true))
            {
                if (raycaster == null) continue;
                raycaster.enabled = false;
            }
        }
    }
}
