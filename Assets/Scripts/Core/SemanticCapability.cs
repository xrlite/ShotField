// 功能属性（可多选）：一个物体可以同时是台面、障碍、镜头锚点与拍摄主体。
//
// 为什么单独一个文件：SemanticRole 只能表达「最主要的那一个角色」，而真实片场里
// 桌子同时是 Surface（能放东西）、Obstacle（挡人走路）和 ShotTarget（这一镜的主体）。
// 用 [Flags] 表达功能属性，role 继续保留为兼容层，不删除、不改语义。
//
// 边界：这里只描述「能做什么」，不描述「长什么样」；实体类型仍由 SemanticMarker.Kind 承担，
// 叙事标签仍由 SemanticMarker.tags 承担，运动类型由运动组件自己声明。

namespace ShotField.Core
{
    [System.Flags]
    public enum SemanticCapability
    {
        None = 0,
        /// <summary>可放置、可站立、可承托道具。</summary>
        Surface = 1 << 0,
        /// <summary>阻挡通行，参与导航阻挡。</summary>
        Obstacle = 1 << 1,
        /// <summary>可作构图锚点（镜头可以对着它）。</summary>
        Anchor = 1 << 2,
        /// <summary>可被选为当前镜头主体。</summary>
        ShotTarget = 1 << 3,
        /// <summary>阻挡导航（与 Obstacle 分开：可挡路但不必挡视线）。</summary>
        NavigationBlocked = 1 << 4
    }
}
