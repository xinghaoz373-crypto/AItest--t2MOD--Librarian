using BaseLib.Abstracts;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using T2Mod.Cards;

namespace T2Mod.Powers;

public abstract class PageStatusPower : T2Power
{
    protected abstract string TitleText { get; }
    protected abstract string DescriptionText { get; }
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public override List<(string, string)> Localization => new PowerLoc(TitleText, DescriptionText, DescriptionText);
}

public abstract class PageTurnPower : PageStatusPower
{
    public override Task AfterSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side,
        IEnumerable<Creature> participants)
        => participants.Contains(Owner) ? PowerCmd.Remove(this) : Task.CompletedTask;
}

public sealed class PageInterruptedPower : PageTurnPower
{
    protected override string TitleText => "行动中断";
    protected override string DescriptionText => "当前行动已被作废。跳过这次行动后移除。";
    protected override string T2IconPath => "res://mod/eff_stagger.ctex";
    public override bool ShouldPlayVfx => false;
}

public sealed class PageEmotionPower : PageStatusPower
{
    protected override string TitleText => "情感";
    protected override string DescriptionText => PageRuntime.EmotionRules ?? "打出战斗书页获得 1 枚情感硬币。该页若打穿格挡、实际获得招架或闪避格挡，或有群攻拼赢，再获得 1 枚。每 4 枚升 1 级，最高 5 级。硬币也为已消耗的 E.G.O 充能。";
    protected override string T2IconPath => "res://mod/eff_aegis.ctex";
    public override int DisplayAmount => PageRuntime.LevelAt(Amount);
    internal override string LiveDetails => Owner.Powers.OfType<IEmotionLevel>().FirstOrDefault()?.CoinDetails ??
        ($"当前情感 {DisplayAmount} 级，硬币 {Amount}/20。" + (Amount < 20
            ? $"再收集 {4 - Amount % 4} 枚升一级。" : "继续获得的硬币仍会为 E.G.O 充能。"));
    public override List<(string, string)> Localization =>
        new PowerLoc(TitleText, DescriptionText, DescriptionText, ("mass.title", "群攻预判"));
}

public sealed class PageTempoPower : PageTurnPower
{
    protected override string TitleText => "迅捷";
    protected override string DescriptionText => "本回合速度提高 {Amount} 点，用于群攻拼点与速度判定。每 2 层使普通攻击牌每段伤害 +1，至多 +2。基础速度为 3，束缚会扣减速度。";
    protected override string T2IconPath => "res://mod/eff_endurance.ctex";
    private int AttackBonus => Math.Clamp(Amount / 2, 0, 2);
    internal override string LiveDetails => $"当前速度 {PageCombat.Speed(Owner)}，普通攻击每段伤害 +{AttackBonus}。";
    public override decimal ModifyDamageAdditive(Creature? target, decimal amount, ValueProp props,
        Creature? dealer, CardModel? source, CardPlay? play)
        => dealer == Owner && props.IsPoweredAttack() && source?.Type == CardType.Attack &&
            BookSignal.IsOrdinary(source) ? AttackBonus : 0;
}

public sealed class PageResonancePower : PageTurnPower
{
    protected override string TitleText => "共振调节";
    protected override string DescriptionText => "通常目标的震颤至少为 2 且等于你的速度时会共振。有此效果时，目标的震颤达到 4 层也会共振。持有者回合结束时清除。";
    protected override string T2IconPath => "res://mod/eff_tremor.ctex";
}

public sealed class PageSlashPower : PageTurnPower
{
    protected override string TitleText => "斩击威力";
    protected override string DescriptionText => "本回合书页的每颗斩击骰威力提高 {Amount}。";
    protected override string T2IconPath => "res://mod/eff_strength.ctex";
}

public sealed class PagePiercePower : PageTurnPower
{
    protected override string TitleText => "突刺威力";
    protected override string DescriptionText => "本回合书页的每颗突刺骰威力提高 {Amount}。";
    protected override string T2IconPath => "res://mod/eff_strength.ctex";
}

public sealed class PageSlashBleedPower : PageTurnPower
{
    protected override string TitleText => "黑云压境";
    protected override string DescriptionText => "本回合斩击骰命中，使目标下回合获得 {Amount} 层流血。";
    protected override string T2IconPath => "res://mod/eff_bleed.ctex";
}

public sealed class PageBluntStaggerPower : PageTurnPower
{
    protected override string TitleText => "打击震荡";
    protected override string DescriptionText => "本回合打击骰命中时额外施加 {Amount} 层混乱。";
    protected override string T2IconPath => "res://mod/eff_stagger.ctex";
}

public sealed class PageBleedBoostPower : PageTurnPower
{
    protected override string TitleText => "锋锐流血";
    protected override string DescriptionText => "本回合由你施加的敌方流血增加 {Amount} 层。";
    protected override string T2IconPath => "res://mod/eff_bleed.ctex";

    public override decimal ModifyPowerAmountGivenAdditive(PowerModel power, Creature giver, decimal amount,
        Creature? target, CardModel? cardSource)
        => giver == Owner && target?.IsEnemy == true && amount > 0 && power is BleedPower ? Amount : 0;
}

public sealed class PageBurnBoostPower : PageTurnPower
{
    protected override string TitleText => "烈焰蔓延";
    protected override string DescriptionText => "本回合由你施加的敌方烧伤增加 {Amount} 层。";
    protected override string T2IconPath => "res://mod/eff_burn.ctex";

    public override decimal ModifyPowerAmountGivenAdditive(PowerModel power, Creature giver, decimal amount,
        Creature? target, CardModel? cardSource)
        => giver == Owner && target?.IsEnemy == true && amount > 0 && power is BurnPower ? Amount : 0;
}

public sealed class PageFocusPower : PageStatusPower
{
    protected override string TitleText => "集火";
    protected override string DescriptionText => "每层使受到的每段攻击额外增加 2 点伤害。自己的回合结束时减少 1 层。";
    protected override string T2IconPath => "res://mod/eff_target.ctex";
    public override PowerType Type => PowerType.Debuff;
    internal override string LiveDetails => $"目前每段攻击额外受到 {Amount * 2} 点伤害。";

    public override decimal ModifyDamageAdditive(Creature? target, decimal amount, ValueProp props,
        Creature? dealer, CardModel? cardSource, CardPlay? cardPlay)
        => target == Owner && props.IsPoweredAttack() ? Amount * 2 : 0;

    public override Task AfterSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side,
        IEnumerable<Creature> participants)
        => participants.Contains(Owner) ? PowerCmd.Decrement(this) : Task.CompletedTask;
}

public sealed class PageBrittlePower : PageStatusPower
{
    protected override string TitleText => "破绽";
    protected override string DescriptionText => "每层使获得的格挡少 2 点，持续到自己回合结束。";
    protected override string T2IconPath => "res://mod/eff_fragile.ctex";
    public override PowerType Type => PowerType.Debuff;
    internal override string LiveDetails => $"每次获得的格挡少 {Amount * 2} 点，最低为 0。";

    public override decimal ModifyBlockAdditive(Creature target, decimal block, ValueProp props,
        CardModel? cardSource, CardPlay? cardPlay)
        => target == Owner ? -Amount * 2 : 0;

    public override Task AfterSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side,
        IEnumerable<Creature> participants)
        => participants.Contains(Owner) ? PowerCmd.Remove(this) : Task.CompletedTask;
}

public sealed class PageParalysisPower : PageStatusPower
{
    protected override string TitleText => "麻痹";
    protected override string DescriptionText => "接下来的 {Amount} 段攻击，每段伤害少 3 点。每段结算后消耗 1 层。";
    protected override string T2IconPath => "res://mod/eff_bind.ctex";
    public override PowerType Type => PowerType.Debuff;

    public override decimal ModifyDamageAdditive(Creature? target, decimal amount, ValueProp props,
        Creature? dealer, CardModel? cardSource, CardPlay? cardPlay)
        => dealer == Owner && props.IsPoweredAttack() ? -3 : 0;

    public override Task AfterDamageGiven(PlayerChoiceContext choiceContext, Creature? dealer,
        DamageResult result, ValueProp props, Creature target, CardModel? cardSource)
        => dealer == Owner && props.IsPoweredAttack() ? PowerCmd.Decrement(this) : Task.CompletedTask;
}

public sealed class PageSealPower : PageStatusPower
{
    protected override string TitleText => "封印";
    protected override string DescriptionText => "接下来的 {Amount} 段攻击伤害为 0。每段结算后消耗 1 层。";
    protected override string T2IconPath => "res://mod/eff_locked.ctex";
    public override PowerType Type => PowerType.Debuff;

    public override decimal ModifyDamageMultiplicative(Creature? target, decimal amount, ValueProp props,
        Creature? dealer, CardModel? cardSource, CardPlay? cardPlay)
        => dealer == Owner && props.IsPoweredAttack() ? 0 : 1;

    public override Task AfterDamageGiven(PlayerChoiceContext choiceContext, Creature? dealer,
        DamageResult result, ValueProp props, Creature target, CardModel? cardSource)
        => dealer == Owner && props.IsPoweredAttack() ? PowerCmd.Decrement(this) : Task.CompletedTask;
}

public sealed class PageEvasionPower : PageStatusPower
{
    protected override string TitleText => "闪避";
    protected override string DescriptionText => "下一段敌方攻击的伤害减少 {Amount}，随后清除。最晚在你的下回合开始时清除。";
    protected override string T2IconPath => "res://mod/eff_endurance.ctex";

    public override decimal ModifyDamageAdditive(Creature? target, decimal amount, ValueProp props,
        Creature? dealer, CardModel? cardSource, CardPlay? cardPlay)
        => target == Owner && dealer != null && dealer.Side != Owner.Side && props.IsPoweredAttack() ? -Amount : 0;

    public override Task AfterDamageReceived(PlayerChoiceContext choiceContext, Creature target,
        DamageResult result, ValueProp props, Creature? dealer, CardModel? cardSource)
        => target == Owner && dealer != null && dealer.Side != Owner.Side && props.IsPoweredAttack()
            ? PowerCmd.Remove(this) : Task.CompletedTask;

    public override Task BeforeSideTurnStart(PlayerChoiceContext choiceContext, CombatSide side,
        IReadOnlyList<Creature> participants, ICombatState combatState)
        => participants.Contains(Owner) ? PowerCmd.Remove(this) : Task.CompletedTask;
}

public sealed class PageEnergyDebtPower : PageStatusPower
{
    protected override string TitleText => "能量透支";
    protected override string DescriptionText => "下回合恢复能量时，失去 {Amount} 点能量。";
    protected override string T2IconPath => "res://mod/ominous_force_power.ctex";
    public override PowerType Type => PowerType.Debuff;

    public override async Task AfterEnergyReset(Player player)
    {
        if (player.Creature != Owner)
            return;
        int debt = Amount;
        await PowerCmd.Remove(this);
        await PlayerCmd.LoseEnergy(debt, player);
    }
}

public sealed class PageTenacityPower : PageStatusPower
{
    protected override string TitleText => "坚韧";
    protected override string DescriptionText => "接下来的 {Amount} 回合开始时，若生命不高于一半，获得 1 层缓冲。";
    protected override string T2IconPath => "res://mod/eff_guard.ctex";

    public override async Task AfterSideTurnStart(CombatSide side, IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (!participants.Contains(Owner) || Owner.IsDead)
            return;
        if (Owner.CurrentHp * 2 <= Owner.MaxHp)
            await PowerCmd.Apply<BufferPower>(new ThrowingPlayerChoiceContext(), Owner, 1, Owner, null);
        await PowerCmd.Decrement(this);
    }
}

public sealed class PageArmorPiercingPower : PageTurnPower
{
    protected override string TitleText => "彻甲弹待发";
    protected override string DescriptionText => "每次远程攻击打穿格挡时消耗 1 层并施加 2 易损。当前剩余 {Amount} 发，本回合结束时清除。";
    protected override string T2IconPath => "res://mod/page_602020_card.ctex";
}

public sealed class PageFrostAmmoPower : PageTurnPower
{
    protected override string TitleText => "冰封弹待发";
    protected override string DescriptionText => "每次远程攻击打穿格挡时消耗 1 层并施加 2 麻痹。当前剩余 {Amount} 发，本回合结束时清除。";
    protected override string T2IconPath => "res://mod/page_602021_card.ctex";
}

public sealed class PageFireAmmoPower : PageTurnPower
{
    protected override string TitleText => "烧夷弹待发";
    protected override string DescriptionText => "每次远程攻击打穿格挡时消耗 1 层并施加 4 烧伤。当前剩余 {Amount} 发，本回合结束时清除。";
    protected override string T2IconPath => "res://mod/page_602022_card.ctex";
}

public sealed class PageTrigramPower : PageStatusPower
{
    protected override string TitleText => "卦象";
    protected override string DescriptionText => "每回合只能启用一种卦象。启用过的卦象需轮遍其余三种才能再次使用。「眞·卦」依当前卦象追加效果。";
    protected override string T2IconPath => "res://mod/page_701021_card.ctex";

    private int _lastTurn;
    private int _used;
    internal int Current { get; private set; }

    private static readonly string[] Names = ["无", "乾", "坤", "坎", "離"];

    internal override string LiveDetails
    {
        get
        {
            bool locked = _lastTurn == Owner.Player?.PlayerCombatState?.TurnNumber;
            var remaining = Enumerable.Range(1, 4).Where(id => (_used & (1 << id)) == 0).Select(id => Names[id]);
            return $"当前卦象为「{Names[Current]}」。\n" +
                (Current > 0 ? PageRuleText.TrigramEffect(Current) + "。\n" : "") +
                $"轮换仍可使用 {string.Join("、", remaining)}。" + (locked ? "本回合的卦象名额已用完。" : "");
        }
    }

    internal static bool CanPlay(Player player, int trigram)
        => player.Creature.GetPower<PageTrigramPower>() is not { } state ||
            (state._lastTurn != player.PlayerCombatState?.TurnNumber && (state._used & (1 << trigram)) == 0);

    internal static async Task Use(PagePlay state, int trigram)
    {
        if (!CanPlay(state.Player, trigram))
            return;
        var current = state.Self.GetPower<PageTrigramPower>() ??
            await PageCombat.Apply<PageTrigramPower>(state, state.Self, 1);
        if (current == null)
            return;
        current._lastTurn = state.Player.PlayerCombatState?.TurnNumber ?? 1;
        current.Current = trigram;
        current._used |= 1 << trigram;
        if (current._used == 0b11110) current._used = 0;
        await Perform(state, trigram);
    }

    internal static async Task Perform(PagePlay state, int trigram)
    {
        bool upgraded = state.Card.IsUpgraded;
        switch (trigram)
        {
            case 1:
                await PageCombat.Apply<QianPower>(state, state.Self, upgraded ? 6 : 4);
                await CardPileCmd.Draw(state.Choice, 2, state.Player);
                break;
            case 2:
                await CreatureCmd.GainBlock(state.Self, upgraded ? 16 : 12, ValueProp.Move, state.Play);
                await PageCombat.Apply<KunPower>(state, state.Self, upgraded ? 60 : 45);
                break;
            case 3:
                await PageCombat.Apply<PageTempoPower>(state, state.Self, upgraded ? 4 : 3);
                await PagePendingPower.Queue(state, state.Self, PageAction.Energy, 1, 1, 1);
                break;
            case 4:
                await PageCombat.Apply<PageBurnBoostPower>(state, state.Self, upgraded ? 3 : 2);
                foreach (var enemy in state.Enemies.OfType<Creature>().Where(enemy => enemy.IsAlive))
                    await PageCombat.Apply<BurnPower>(state, enemy, upgraded ? 6 : 4);
                break;
        }
    }
}

public sealed class PageContractPower : PageStatusPower
{
    protected override string TitleText => "未署名合同";
    protected override string DescriptionText => "回合结束时结算合同条件。每份达成的合同在下回合给予 1 点能量和 6 点格挡。每份失败的合同下回合少 1 点能量。";
    protected override string T2IconPath => "res://mod/page_704102_card.ctex";

    private List<int> _contracts = [];
    private bool _usedAdjustedCost;
    private bool _gainedDefenseBlock;

    internal void Add(int id) => _contracts.Add(id);

    internal static void RecordDefense(Creature creature)
    {
        if (creature.GetPower<PageContractPower>() is { } active)
            active._gainedDefenseBlock = true;
    }

    protected override void DeepCloneFields()
    {
        base.DeepCloneFields();
        _contracts = [.. _contracts];
    }

    internal override string LiveDetails => string.Join("\n", _contracts.Select(id =>
        (MeetsCondition(id) ? "当前已达成 · " : "当前未达成 · ") + PageRuleText.ContractName(id)));

    private bool MeetsCondition(int id) => id switch
    {
        1 => _usedAdjustedCost,
        2 => Owner.Player?.PlayerCombatState?.Hand.Cards.Where(card => !card.EnergyCost.CostsX)
                  .Select(card => card.EnergyCost.Canonical).Distinct().Count() >= 2,
        3 => _gainedDefenseBlock,
        4 => Owner.GetPowerAmount<StrengthPower>() > 0,
        5 => PageCombat.EmotionLevel(Owner) >= 2,
        _ => false,
    };

    public override Task BeforeCardPlayed(CardPlay cardPlay)
    {
        if (cardPlay.Player.Creature == Owner &&
            !cardPlay.Card.EnergyCost.CostsX &&
            cardPlay.Resources.EnergyValue != cardPlay.Card.EnergyCost.Canonical)
            _usedAdjustedCost = true;
        return Task.CompletedTask;
    }

    public override async Task BeforeSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (!participants.Contains(Owner) || Owner.Player == null)
            return;

        var recipient = Owner;
        int successes = _contracts.Count(MeetsCondition);
        int failed = _contracts.Count - successes;
        await PowerCmd.Remove(this);
        if (successes > 0)
        {
            await PowerCmd.Apply<PageEnergyCreditPower>(choiceContext, recipient, successes, recipient, null);
            await PowerCmd.Apply<BlockNextTurnPower>(choiceContext, recipient, successes * 6, recipient, null);
        }
        if (failed > 0)
            await PowerCmd.Apply<PageEnergyDebtPower>(choiceContext, recipient, failed, recipient, null);
    }
}

public sealed class PageEnergyCreditPower : PageStatusPower
{
    protected override string TitleText => "合同酬金";
    protected override string DescriptionText => "下回合恢复能量时，额外获得 {Amount} 点能量。";
    protected override string T2IconPath => "res://mod/page_704106_card.ctex";

    public override async Task AfterEnergyReset(Player player)
    {
        if (player.Creature != Owner)
            return;
        int credit = Amount;
        await PowerCmd.Remove(this);
        await PlayerCmd.GainEnergy(credit, player);
    }
}
