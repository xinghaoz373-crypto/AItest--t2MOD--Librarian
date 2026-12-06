using BaseLib.Abstracts;

namespace T2Mod.Powers;

/// <summary>
/// 本模组自定义能力的共同基类 —— 只为省掉「三行图标路径」的重复。
///
/// <c>CustomPowerModel</c> 要分别实现 <c>CustomPackedIconPath</c>（图标栏小图）、
/// <c>CustomBigIconPath</c>（悬浮大图）、<c>CustomBigBetaIconPath</c>（beta 版大图），
/// 三者本项目一律指向同一张 <c>.ctex</c>，所以收成一个 <see cref="IconPath"/>。
///
/// ⚠️ 子类**必须**给非空路径：BaseLib 的 <c>PackedIconPath</c> Harmony 补丁只在
/// 「实现了 <c>ICustomPower</c> 且返回非 null」时才接管，而 <c>CustomPowerModel</c> 已经实现该接口
/// —— 所以返回 null 会落到原版路径 <c>atlases/power_atlas.sprites/&lt;id&gt;.tres</c>，
/// 对模组能力必然不存在 → 显示成引擎的「缺失」占位图。
/// </summary>
public abstract class T2Power : CustomPowerModel
{
    /// <summary>图标资源路径（`.pck` 内的 `.ctex`）。</summary>
    protected abstract string T2IconPath { get; }

    public override string CustomPackedIconPath => T2IconPath;

    public override string CustomBigIconPath => T2IconPath;

    public override string CustomBigBetaIconPath => T2IconPath;

    internal virtual string? LiveDetails => null;
}
