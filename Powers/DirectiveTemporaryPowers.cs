using BaseLib.Abstracts;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using T2Mod.Relics;

namespace T2Mod.Powers;

// ────────────────────────────────────────────────────────────────────────
// 「指令目标」奖励的临时力量 / 临时敏捷 —— 只持续 1 回合。
//
// ⚠️ 为什么必须继承原版的抽象类：`TemporaryStrengthPower` 是**抽象类**，不能直接施加。
// 引擎的设计是「每个给临时力量的效果都自己派生一个子类」，基类负责
// 「施加真正的力量 + 回合结束收回」这套逻辑，子类只需要 `OriginModel`。
// 派生成本极低（原版 `CoordinatePower` 全文就是一行），没理由自己重造轮子。
//
// ⚠️ 那怎么给它们图标？原版 `PowerModel.PackedIconPath` 是 **non-virtual** 的，
// 拿不到 `CustomPowerModel` 的图标覆盖。**解法：额外实现 `ICustomPower` 接口** ——
// BaseLib 的 `PackedIconPath` Harmony 补丁判定是 `__instance is ICustomPower`
// （与基类是谁无关），所以只要实现了接口并返回非 null 路径，图标就生效。
// （BaseLib 另有 `CustomTemporaryPowerModelWrapper`，但它的 Apply 走**反射**
//  `InvokeGeneric`，风险更高，故不采用。）
// ────────────────────────────────────────────────────────────────────────

/// <summary>「指令目标」奖励的**临时**力量 —— 只持续 1 回合。</summary>
public sealed class DirectiveStrengthPower : TemporaryStrengthPower, ICustomPower
{
    /// <summary>来源 = 食指专属遗物。<c>TemporaryStrengthPower.Title</c> 支持 RelicModel，不会抛。</summary>
    public override AbstractModel OriginModel => ModelDb.Relic<IndexDirectiveRelic>();

    public string? CustomPackedIconPath => "res://mod/eff_strength.ctex";
    public string? CustomBigIconPath => "res://mod/eff_strength.ctex";
    public string? CustomBigBetaIconPath => "res://mod/eff_strength.ctex";
}

/// <summary>「指令目标」奖励的**临时**敏捷 —— 只持续 1 回合。见 <see cref="DirectiveStrengthPower"/>。</summary>
public sealed class DirectiveDexterityPower : TemporaryDexterityPower, ICustomPower
{
    public override AbstractModel OriginModel => ModelDb.Relic<IndexDirectiveRelic>();

    public string? CustomPackedIconPath => "res://mod/eff_endurance.ctex";
    public string? CustomBigIconPath => "res://mod/eff_endurance.ctex";
    public string? CustomBigBetaIconPath => "res://mod/eff_endurance.ctex";
}
