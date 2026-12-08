// 场景门禁：Spatial 场景只跑 Spatial 自己的代码，老主线（SC01 系）自举体全部让路。
//
// 为什么需要：老主线有 22 个 [RuntimeInitializeOnLoadMethod] 自举体（欢迎面板、事件系统补件、
// 后期、主题订阅……）。它们与场景无关，只要进 Play / 进设备就会无条件创建对象。
// 在 SP01_MVP 里实测后果：WelcomeHubOverlay 直接盖住沙盘 Stage，UiRaycastGuard 自建
// EventSystem，P5RuntimeBootstrap 报「未装配」——Spatial 场景被老主线污染。
//
// 判定口径（唯一规则，改这里就全改）：
//   活动场景名以 "SP01" 开头（序数比较）即视为 Spatial 场景。
//   与 SP01/SandboxTourCapture.cs 里既有的 scene.name.StartsWith("SP01") 完全同规则，
//   两处若要改必须一起改。
//
// 边界与已知取舍：
//   - 只看 SceneManager.GetActiveScene()，不看叠加加载的场景；SP01 目前是单场景，不受影响。
//   - SubsystemRegistration 阶段的静态复位（ActorSelection / AudioDirector / JiangnanBridge）
//     发生在任何场景就绪之前，一律不加门禁：它们只清静态字段，跳过反而会留脏状态。
//   - SP01/SandboxTourCapture.cs 是 SP01 自己的取证入口，**不加门禁**。
//   - Studio 程序集不引用 ShotField.Core（既有约定，用反射跨程序集），
//     所以 Studio 下的两个自举体就地写同一行规则，注释指向本文件。

using System;
using UnityEngine.SceneManagement;

namespace ShotField.Core
{
    public static class SpatialSceneGate
    {
        /// <summary>Spatial 场景名前缀。</summary>
        public const string SpatialScenePrefix = "SP01";

        /// <summary>当前活动场景是否为 Spatial 场景（SP01_*）。</summary>
        public static bool IsSpatialScene()
        {
            var scene = SceneManager.GetActiveScene();
            return scene.IsValid() && scene.name.StartsWith(SpatialScenePrefix, StringComparison.Ordinal);
        }

        /// <summary>老主线自举体的统一早退条件：Spatial 场景里直接 return。</summary>
        public static bool ShouldSkipLegacyBootstrap() => IsSpatialScene();
    }
}
