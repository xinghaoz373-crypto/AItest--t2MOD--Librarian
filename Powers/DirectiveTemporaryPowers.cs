using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using T2Mod.Relics;

namespace T2Mod.Powers;

/// <summary>
/// 「指令目标」奖励的**临时**力量 —— 只持续 1 回合。
///
/// ⚠️ 原版的 <c>TemporaryStrengthPower</c> 是**抽象类**，不能直接施加：
/// 引擎的设计是「每个给临时力量的效果都自己派生一个子类」，
/// 基类负责「施加真正的力量 + 回合结束收回」这套逻辑，
/// 子类只需要提供 <see cref="OriginModel"/>（是谁给的，用于名称与悬浮提示）。
///
/// 派生成本极低（原版 <c>CoordinatePower</c> 全文就是一行），所以没有理由自己重造轮子 ——
/// 直接继承即可获得正确的力量叠加、图标、以及「回合结束收回」的时机。
/// </summary>
public sealed class DirectiveStrengthPower : TemporaryStrengthPower
{
    /// <summary>来源 = 食指专属遗物。<c>TemporaryStrengthPower.Title</c> 支持 RelicModel，不会抛。</summary>
    public override AbstractModel OriginModel => ModelDb.Relic<IndexDirectiveRelic>();
}

/// <summary>「指令目标」奖励的**临时**敏捷 —— 只持续 1 回合。见 <see cref="DirectiveStrengthPower"/>。</summary>
public sealed class DirectiveDexterityPower : TemporaryDexterityPower
{
    public override AbstractModel OriginModel => ModelDb.Relic<IndexDirectiveRelic>();
}
