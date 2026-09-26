using BaseLib.Abstracts;
using BaseLib.Utils;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;

namespace T2Mod.Powers;

// ────────────────────────────────────────────────────────────────────────
// 「卦象」页（乾 / 坤）配套的两个 1 回合自身增益。
//
// ⚠️ 这两个能力的**存在意义不只是卡牌效果** —— 它们让卡池里有了 `CardType.Power` 的卡，
// 而**商店固定有一个 Power（能力）卡槽**（`MerchantInventory._coloredCardTypes` =
// Attack, Attack, Skill, Skill, **Power**）。池里一张 Power 都没有时，
// `CardFactory.CreateForMerchant` 会抛「Can't generate valid rarity for merchant card type Power」
// → **进商店直接黑屏**。这是与 DEVELOPMENT_LOG §19「池内不能全 Basic」同类的陷阱：
// **池子必须覆盖游戏会点名的类别**。
//
// ⚠️ 生命周期（本项目已查证的机制）：**Power 层数不会自动递减** ——
// `PowerCmd.TickDownDuration` 由每个 duration 型能力自己在某个钩子里调。
// 所以「本回合」的失效一律由本类自己在**承载者回合结束时**清空层数（清零即被引擎移除）。
// ────────────────────────────────────────────────────────────────────────

/// <summary>乾 —— 本回合**造成的**伤害提高 2 点（「乾」页的「击中目标时伤害+2」）。</summary>
public sealed class QianPower : T2Power
{
    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override List<(string, string)> Localization => new PowerLoc(
        Title: "乾",
        Description: "本回合造成的伤害提高 {Amount} 点。回合结束时解除。",
        SmartDescription: "",
        ExtraLoc: []
    );

    protected override string T2IconPath => "res://mod/page_701021_card.ctex";

    /// <summary>造成的伤害 +<c>Amount</c>（返回值是「加多少」，不是加完是多少）。</summary>
    public override decimal ModifyDamageAdditive(Creature? target, decimal amount, ValueProp props,
                                                Creature? dealer, CardModel? cardSource, CardPlay? cardPlay)
    {
        return dealer == Owner ? Amount : 0m;
    }

    public override async Task AfterSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side,
                                               IEnumerable<Creature> participants)
    {
        if (Owner == null || side != Owner.Side)
            return;

        await PowerCmd.ModifyAmount(choiceContext, this, -Amount, Owner, null, false);
    }
}

/// <summary>坤 —— 本回合**受到的**伤害降低（「坤」页的「被击中时所受伤害-30%」）。
/// 层数存的就是**减伤百分比**（30 = 降低 30%，升级后 40），这样可以随升级变化。</summary>
public sealed class KunPower : T2Power
{
    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override List<(string, string)> Localization => new PowerLoc(
        Title: "坤",
        Description: "本回合受到的伤害降低 {Amount}%。回合结束时解除。",
        SmartDescription: "",
        ExtraLoc: []
    );

    protected override string T2IconPath => "res://mod/page_701022_card.ctex";

    /// <summary>
    /// 受到的伤害倍率（返回值是**倍率**，与脆弱 ×1.5 同理）。
    /// 由层数换算：层数 30 → 受到 70%。
    /// </summary>
    public override decimal ModifyDamageMultiplicative(Creature? target, decimal amount, ValueProp props,
                                                       Creature? dealer, CardModel? cardSource, CardPlay? cardPlay)
    {
        if (target != Owner)
            return 1m;

        var mitigation = Amount;
        if (mitigation <= 0)
            return 1m;
        if (mitigation > 100)
            mitigation = 100;   // 兜底：别变成负伤害

        return (100m - mitigation) / 100m;
    }

    public override async Task AfterSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side,
                                               IEnumerable<Creature> participants)
    {
        if (Owner == null || side != Owner.Side)
            return;

        await PowerCmd.ModifyAmount(choiceContext, this, -Amount, Owner, null, false);
    }
}
