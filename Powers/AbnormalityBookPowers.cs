using BaseLib.Abstracts;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using T2Mod.Cards;

namespace T2Mod.Powers;

public sealed class JudgementBookPower : T2Power
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    protected override string T2IconPath => JudgementBook.PortraitAsset;

    public override List<(string, string)> Localization => new PowerLoc(
        "审判", "攻击牌每段打穿敌人的格挡时为其叠加罪孽。",
        "攻击牌每段打穿敌人的格挡时，对其施加 {Amount} 层罪孽。目标回合开始时若有至少 5 层，清空并造成其最大生命 20% 的无视格挡伤害，至少 12 点。");

    public override async Task AfterDamageGiven(PlayerChoiceContext choiceContext, Creature? dealer,
        DamageResult result, ValueProp props, Creature target, CardModel? cardSource)
    {
        var receiver = result.Receiver;
        if (dealer != Owner || cardSource?.Type != CardType.Attack || !props.IsPoweredAttack() ||
            result.UnblockedDamage <= 0 || !receiver.IsAlive || !receiver.IsEnemy)
            return;

        await PowerCmd.Apply<AbnormalitySinPower>(choiceContext, receiver, Amount, Owner, cardSource);
    }
}

public sealed class AbnormalitySinPower : T2Power
{
    private const int Threshold = 5;
    private const int HealthPercent = 20;
    private const int MinimumDamage = 12;

    public override PowerType Type => PowerType.Debuff;
    public override PowerStackType StackType => PowerStackType.Counter;
    protected override string T2IconPath => "res://mod/eff_sin.ctex";

    public override List<(string, string)> Localization => new PowerLoc(
        "罪孽",
        $"回合开始时，若达到 {Threshold} 层则清除全部罪孽，并受到相当于最大体力 {HealthPercent}% 的无视格挡伤害（至少 {MinimumDamage} 点）。",
        "");

    internal override string LiveDetails => $"当前 {Amount}/{Threshold} 层。" +
        (Owner.HasPower<LibraryLongArmPower>()
            ? "长臂会免疫罪孽伤害。"
            : $"以当前生命上限计算，达到门槛时受到 {TriggerDamage} 点伤害。");

    private int TriggerDamage => Math.Max(MinimumDamage, (int)((long)Owner.MaxHp * HealthPercent / 100));

    public override async Task AfterSideTurnStart(CombatSide side, IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (Amount < Threshold || !Owner.IsAlive || !participants.Contains(Owner))
            return;

        var target = Owner;
        var applier = Applier;
        int damage = TriggerDamage;
        Flash();
        await PowerCmd.Remove(this);
        if (!target.HasPower<LibraryLongArmPower>())
            await CreatureCmd.Damage(new ThrowingPlayerChoiceContext(), target, damage,
                ValueProp.Unpowered | ValueProp.Unblockable, applier, null, null);
    }
}

public sealed class BloodObsessionBookPower : T2Power
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    protected override string T2IconPath => BloodObsessionBook.PortraitAsset;

    public override List<(string, string)> Localization => new PowerLoc(
        "血之渴望", "攻击牌打穿格挡时施加流血。施加给敌人的流血和你受到的流血都翻倍，包含本页施加的流血。",
        "攻击牌每段打穿格挡时施加 {Amount} 层流血。施加给敌人的流血和你受到的流血都翻倍，包含本页施加的流血。");

    public override decimal ModifyPowerAmountGivenMultiplicative(PowerModel power, Creature giver, decimal amount,
        Creature? target, CardModel? cardSource)
    {
        return power is BleedPower && giver == Owner && amount > 0 && target is { IsEnemy: true } ? 2m : 1m;
    }

    public override bool TryModifyPowerAmountReceived(PowerModel canonicalPower, Creature target,
        decimal amount, Creature? applier, out decimal modifiedAmount)
    {
        bool doubled = target == Owner && canonicalPower is BleedPower && amount > 0;
        modifiedAmount = doubled ? amount * 2 : amount;
        return doubled;
    }

    public override async Task AfterDamageGiven(PlayerChoiceContext choiceContext, Creature? dealer,
        DamageResult result, ValueProp props, Creature target, CardModel? cardSource)
    {
        var receiver = result.Receiver;
        if (dealer != Owner || cardSource?.Type != CardType.Attack || !props.IsPoweredAttack() ||
            result.UnblockedDamage <= 0 || !receiver.IsAlive || !receiver.IsEnemy)
            return;

        await PowerCmd.Apply<BleedPower>(choiceContext, receiver, Amount, Owner, cardSource);
    }
}

public sealed class SeventhBulletBookPower : T2Power
{
    internal const int BonusPerHit = 2;
    internal const int CycleLength = 7;
    private int _attacksPlayed;

    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public override int DisplayAmount => _attacksPlayed;
    protected override string T2IconPath => SeventhBulletBook.PortraitAsset;

    public override List<(string, string)> Localization => new PowerLoc(
        "第七颗子弹",
        $"攻击牌每段伤害提高 {BonusPerHit} 点。每打出 {CycleLength} 张攻击牌，齐射一次。",
        $"攻击牌每段伤害提高 {BonusPerHit} 点。每打出 {CycleLength} 张攻击牌，对所有敌人造成 {{Amount}} 点无视格挡的伤害。齐射使你失去 3 点生命。");

    internal override string LiveDetails =>
        $"齐射进度 {_attacksPlayed}/{CycleLength}，还需打出 {CycleLength - _attacksPlayed} 张攻击牌。";

    public override decimal ModifyDamageAdditive(Creature? target, decimal amount, ValueProp props,
        Creature? dealer, CardModel? cardSource, CardPlay? cardPlay)
    {
        return dealer == Owner && cardSource?.Type == CardType.Attack && props.IsPoweredAttack() ? BonusPerHit : 0;
    }

    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (cardPlay.Card.Owner.Creature != Owner || cardPlay.Card.Type != CardType.Attack)
            return;

        _attacksPlayed = (_attacksPlayed + 1) % CycleLength;
        InvokeDisplayAmountChanged();
        if (_attacksPlayed != 0 || Owner.CombatState is not { } combat)
            return;

        Flash();
        var enemies = combat.HittableEnemies.Where(enemy => enemy.IsAlive).ToArray();
        await CreatureCmd.Damage(choiceContext, enemies, Amount, ValueProp.Unpowered | ValueProp.Unblockable,
            Owner, null, null);
        if (Owner.IsAlive && !CombatManager.Instance.IsOverOrEnding)
            await CreatureCmd.Damage(choiceContext, Owner, 3, ValueProp.Unpowered | ValueProp.Unblockable,
                                     null, null, null);
    }
}
