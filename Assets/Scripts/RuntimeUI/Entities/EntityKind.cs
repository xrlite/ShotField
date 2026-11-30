namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 实体类别。只区分「怎么摆、怎么归一化、能不能抓」三件事，
    /// 不承担任何生成逻辑 —— 生成在 <see cref="TabletopProxyVisual"/>。
    /// </summary>
    public enum EntityKind { Person, Vehicle, Building }

    /// <summary>
    /// 每类实体的摆放策略。一张表说完，不建系统。
    /// 归一化基准：Person 按身高（1.7 m）、Vehicle 按车长（4.5 m）、Building 按最大边。
    /// 沙盘缩放统一走 TabletopDirector.miniScale（0.05）→ Person 落 8.5 cm。
    /// </summary>
    public readonly struct EntityVisualPolicy
    {
        /// <summary>真实尺度下的基准长度（米）。Building 为 0 表示「按最大边自适应」。</summary>
        public readonly float RealExtent;
        /// <summary>是否竖直摆放（人/楼竖直，车水平）。</summary>
        public readonly bool Upright;
        /// <summary>是否有朝向（人朝前、车朝前；楼无）。</summary>
        public readonly bool HasFacing;
        /// <summary>是否可被抓取拖动。</summary>
        public readonly bool Grabbable;
        /// <summary>是否走位（人走、车沿路径、楼静态）。</summary>
        public readonly bool Walks;
        /// <summary>true=按高度归一化，false=按最大边。</summary>
        public readonly bool NormalizeByHeight;

        private EntityVisualPolicy(float realExtent, bool upright, bool hasFacing,
            bool grabbable, bool walks, bool normalizeByHeight)
        {
            RealExtent = realExtent; Upright = upright; HasFacing = hasFacing;
            Grabbable = grabbable; Walks = walks; NormalizeByHeight = normalizeByHeight;
        }

        /// <summary>沙盘缩放系数（与 TabletopDirector.miniScale 对齐）。</summary>
        public const float SandboxScale = 0.05f;

        /// <summary>该类在沙盘上的目标高度/长度（米）。</summary>
        public float SandboxExtent => RealExtent * SandboxScale;

        public static EntityVisualPolicy For(EntityKind kind) => kind switch
        {
            // 1.7 m 真人 → 沙盘 8.5 cm
            EntityKind.Person   => new EntityVisualPolicy(1.7f,  true,  true,  true,  true,  true),
            // 4.5 m 车长 → 22.5 cm
            EntityKind.Vehicle  => new EntityVisualPolicy(4.5f,  false, true,  true,  true,  false),
            // 建筑按最大边自适应、静态、不可抓
            EntityKind.Building => new EntityVisualPolicy(0f,    true,  false, false, false, false),
            _ => throw new System.ArgumentOutOfRangeException(nameof(kind), kind, "未定义实体类别"),
        };

        /// <summary>
        /// 按策略把 targetHeight 换算成导入时该传的值。
        /// Building 给 0 时由调用方用包围盒最大边兜底。
        /// </summary>
        public float ResolveImportHeight(float measuredExtent)
            => NormalizeByHeight ? SandboxExtent
             : (SandboxExtent > 0.0001f ? SandboxExtent : measuredExtent);
    }
}
