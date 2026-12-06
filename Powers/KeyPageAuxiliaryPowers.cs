using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;

namespace T2Mod.Powers;

public sealed class KeyPoisePower : PageStatusPower
{
    protected override string TitleText => "振奋";
    protected override string DescriptionText => "每次获得的混乱少 {Amount} 层。自己的下回合开始时消失。";
    protected override string T2IconPath => "res://mod/eff_endurance.ctex";

    public override bool TryModifyPowerAmountReceived(PowerModel power, Creature target, decimal amount, Creature? applier, out decimal modified)
    {
        bool applies = power is StaggerPower && target == Owner && amount > 0;
        modified = applies ? Math.Max(0, amount - Amount) : amount;
        return applies;
    }

    public override Task BeforeSideTurnStart(PlayerChoiceContext ctx, CombatSide side, IReadOnlyList<Creature> participants, ICombatState combat)
        => participants.Contains(Owner) ? PowerCmd.Remove(this) : Task.CompletedTask;
}

public sealed class KeyThreadPower : PageStatusPower
{
    protected override string TitleText => "傀儡线";
    protected override string DescriptionText => "每回合开始时随机获得 1 临时力量或敏捷。首次受到致命伤害时保留 1 生命，随后线断开。";
    protected override string T2IconPath => "res://mod/eff_bind.ctex";
    public override PowerStackType StackType => PowerStackType.Single;

    public override bool ShouldDie(Creature creature) => creature != Owner;

    public override async Task AfterPreventingDeath(Creature creature)
    {
        if (creature != Owner) return;
        await CreatureCmd.Heal(Owner, 1);
        await PowerCmd.Remove(this);
    }

    public override async Task AfterSideTurnStart(CombatSide side, IReadOnlyList<Creature> participants, ICombatState state)
    {
        if (!participants.Contains(Owner) || Owner.IsDead || (Owner.Player ?? Applier?.Player) is not { } player) return;
        var ctx = new ThrowingPlayerChoiceContext();
        if (player.RunState.Rng.CombatCardGeneration.NextInt(2) == 0)
            await PowerCmd.Apply<DirectiveStrengthPower>(ctx, Owner, 1, Applier, null);
        else
            await PowerCmd.Apply<DirectiveDexterityPower>(ctx, Owner, 1, Applier, null);
    }
}

public sealed class KeyDesignationPower : PageStatusPower
{
    protected override string TitleText => "收尾工作的集火";
    protected override string DescriptionText => "受到的每段攻击伤害每层提高 2 点，持续到来源标记其他敌人或战斗结束。";
    protected override string T2IconPath => "res://mod/eff_target.ctex";
    public override PowerType Type => PowerType.Debuff;

    public override decimal ModifyDamageAdditive(Creature? target, decimal amount, ValueProp props, Creature? dealer, CardModel? cardSource, CardPlay? play)
        => target == Owner && props.IsPoweredAttack() ? Amount * 2 : 0;
}
