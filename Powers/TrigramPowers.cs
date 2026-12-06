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

/// <summary>乾在打出回合增强每段攻击伤害。</summary>
public sealed class QianPower : T2Power
{
    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override List<(string, string)> Localization => new PowerLoc(
        Title: "乾",
        Description: "本回合每段攻击伤害提高 {Amount} 点。回合结束时解除。",
        SmartDescription: "",
        ExtraLoc: []
    );

    protected override string T2IconPath => "res://mod/page_701021_card.ctex";

    /// <summary>造成的伤害 +<c>Amount</c>（返回值是「加多少」，不是加完是多少）。</summary>
    public override decimal ModifyDamageAdditive(Creature? target, decimal amount, ValueProp props,
                                                Creature? dealer, CardModel? cardSource, CardPlay? cardPlay)
    {
        return dealer == Owner && props.IsPoweredAttack() ? Amount : 0m;
    }

    public override Task AfterSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side,
                                           IEnumerable<Creature> participants)
        => participants.Contains(Owner) ? PowerCmd.Remove(this) : Task.CompletedTask;
}

/// <summary>坤的层数是减伤百分比，持续到持有者下回合开始。</summary>
public sealed class KunPower : T2Power
{
    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override List<(string, string)> Localization => new PowerLoc(
        Title: "坤",
        Description: "直到你的下回合开始，受到的伤害降低 {Amount}%。",
        SmartDescription: "",
        ExtraLoc: []
    );

    protected override string T2IconPath => "res://mod/page_701022_card.ctex";

    /// <summary>
    /// 受到的伤害倍率（返回值是**倍率**，与脆弱 ×1.5 同理）。
    /// 由层数换算：层数 45 → 受到 55%。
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

    public override Task BeforeSideTurnStart(PlayerChoiceContext choiceContext, CombatSide side,
                                             IReadOnlyList<Creature> participants, ICombatState combatState)
        => participants.Contains(Owner) ? PowerCmd.Remove(this) : Task.CompletedTask;
}
