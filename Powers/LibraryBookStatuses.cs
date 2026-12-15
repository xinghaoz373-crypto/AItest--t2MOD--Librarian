using HarmonyLib;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.ValueProps;
using T2Mod.Cards;

namespace T2Mod.Powers;

public sealed class LibraryBookQueuePower : PageStatusPower
{
    private List<(BookFrame Frame, BookEffect Effect, int Amount)> _outstanding = [];
    private List<(BookFrame Frame, BookEffect Effect, int Amount)> _ready = [];

    protected override string TitleText => "异想体·下一幕";
    protected override string DescriptionText => "有异想体书页的效果会在这名角色下回合开始时结算。";
    protected override string T2IconPath => "res://mod/eff_aegis.ctex";
    internal override string LiveDetails => string.Join("\n",
        _ready.Select(effect => QueueLine(effect.Frame, effect.Effect, effect.Amount, "本幕"))
            .Concat(_outstanding.Select(effect => QueueLine(effect.Frame, effect.Effect, effect.Amount, "下一幕"))));

    private static string QueueLine(BookFrame frame, BookEffect effect, int amount, string when)
        => $"{frame.Source.Title} · {when}开始 · {LibraryBookStatusText.Effect(effect, amount)}";

    protected override void DeepCloneFields()
    {
        base.DeepCloneFields();
        _outstanding = [];
        _ready = [];
    }

    internal static async Task Queue(BookFrame frame, BookEffect effect, int amount)
    {
        var queue = await frame.Apply<LibraryBookQueuePower>(frame.Target, 1);
        queue?._outstanding.Add((frame, effect, amount));
    }

    public override Task BeforeSideTurnStart(PlayerChoiceContext ctx, CombatSide side,
        IReadOnlyList<Creature> participants, ICombatState state)
    {
        if (participants.Contains(Owner))
        {
            _ready.AddRange(_outstanding);
            _outstanding.Clear();
        }
        return Task.CompletedTask;
    }

    public override Task AfterSideTurnStart(CombatSide side, IReadOnlyList<Creature> participants, ICombatState state)
        => Owner.Player == null && participants.Contains(Owner)
            ? Settle(new ThrowingPlayerChoiceContext()) : Task.CompletedTask;

    public override Task AfterPlayerTurnStart(PlayerChoiceContext ctx, Player player)
        => player.Creature == Owner ? Settle(ctx) : Task.CompletedTask;

    private async Task Settle(PlayerChoiceContext ctx)
    {
        var effects = _ready.ToArray();
        _ready.Clear();
        foreach (var (frame, effect, amount) in effects)
        {
            await LibraryBookEffects.Execute(frame with { Choice = ctx }, effect, amount);
            await PageResolutionPower.Record(ctx, frame.Source, [QueueLine(frame, effect, amount, "本幕")]);
        }
        if (_outstanding.Count == 0)
            await PowerCmd.Remove(this);
        else if (_outstanding.Count != Amount)
            await PowerCmd.ModifyAmount(ctx, this, _outstanding.Count - Amount, Owner, null, silent: true);
    }
}

public sealed class LibraryNailPower : PageStatusPower
{
    protected override string TitleText => "钉";
    protected override string DescriptionText => "「钉与锤」的持有者用普通攻击或打击骰命中时拔掉所有钉子，每根造成 5 点无视格挡伤害。";
    internal override string LiveDetails => $"当前 {Amount} 根钉，拔除会造成 {Amount * 6} 点额外伤害。";
    protected override string T2IconPath => "res://mod/eff_stagger.ctex";
    public override PowerType Type => PowerType.Debuff;
}

public sealed class LibraryFrostPower : PageStatusPower
{
    protected override string TitleText => "霜凌";
    protected override string DescriptionText => "每次施加霜凌后，若已经达到 3 层，作废当前行动并清除全部霜凌。";
    internal override string LiveDetails => $"当前霜凌 {Amount}/3。";
    protected override string T2IconPath => "res://mod/eff_bind.ctex";
    public override PowerType Type => PowerType.Debuff;
}

public sealed class LibraryPleasurePower : PageStatusPower
{
    protected override string TitleText => "快感";
    protected override string DescriptionText => "达到 3 层时，清除全部快感，受到 8 点无视格挡伤害和 12 混乱。";
    internal override string LiveDetails => $"当前快感 {Amount}/3。";
    protected override string T2IconPath => "res://mod/eff_stagger.ctex";
    public override PowerType Type => PowerType.Debuff;
}

public sealed class LibraryAromaPower : PageStatusPower
{
    protected override string TitleText => "余香";
    protected override string DescriptionText => "这名角色回合开始时获得等同于余香层数的混乱，随后余香减半并向下取整。";
    internal override string LiveDetails => $"下回合开始获得 {Amount} 混乱，余香剩 {Amount / 2} 层。";
    protected override string T2IconPath => "res://mod/eff_tremor.ctex";
    public override PowerType Type => PowerType.Debuff;

    public override async Task AfterSideTurnStart(CombatSide side, IReadOnlyList<Creature> participants, ICombatState state)
    {
        if (!participants.Contains(Owner) || !Owner.IsAlive)
            return;
        var ctx = new ThrowingPlayerChoiceContext();
        await PowerCmd.Apply<StaggerPower>(ctx, Owner, Amount, Applier, null);
        await PowerCmd.ModifyAmount(ctx, this, -(Amount - Amount / 2), Owner, null);
    }
}

public sealed class LibraryAttackEdgePower : PageTurnPower
{
    protected override string TitleText => "异想体·强袭";
    protected override string DescriptionText => "本回合每段攻击额外造成 {Amount} 点伤害。";
    protected override string T2IconPath => "res://mod/eff_strength.ctex";
    public override decimal ModifyDamageAdditive(Creature? target, decimal amount, ValueProp props,
        Creature? dealer, CardModel? source, CardPlay? play)
        => dealer == Owner && props.IsPoweredAttack() ? Amount : 0;
}

public sealed class LibraryBurnEdgePower : PageTurnPower
{
    protected override string TitleText => "异想体·余烬";
    protected override string DescriptionText => "本回合每段攻击命中额外施加 {Amount} 层烧伤。";
    protected override string T2IconPath => "res://mod/eff_burn.ctex";
    public override Task AfterDamageGiven(PlayerChoiceContext ctx, Creature? dealer, DamageResult result,
        ValueProp props, Creature target, CardModel? source)
        => dealer == Owner && result.Receiver is { IsAlive: true } foe && foe.Side != Owner.Side &&
           props.IsPoweredAttack() && result.UnblockedDamage > 0 ? Apply(ctx, foe, source) : Task.CompletedTask;

    private async Task Apply(PlayerChoiceContext ctx, Creature foe, CardModel? source)
        => await PowerCmd.Apply<BurnPower>(ctx, foe, Amount, Owner, source);
}

public sealed class LibraryStaggerEdgePower : PageTurnPower
{
    protected override string TitleText => "异想体·回响";
    protected override string DescriptionText => "本回合每段攻击命中额外施加 {Amount} 混乱。";
    protected override string T2IconPath => "res://mod/eff_stagger.ctex";
    public override async Task AfterDamageGiven(PlayerChoiceContext ctx, Creature? dealer, DamageResult result,
        ValueProp props, Creature target, CardModel? source)
    {
        if (dealer == Owner && result.Receiver is { IsAlive: true } foe && foe.Side != Owner.Side &&
            props.IsPoweredAttack() && result.UnblockedDamage > 0)
            await PowerCmd.Apply<StaggerPower>(ctx, foe, Amount, Owner, source);
    }
}

public sealed class LibraryGiftPower : PageStatusPower
{
    protected override string TitleText => "小小礼物";
    protected override string DescriptionText => "持有者在之后第 {Amount} 次结束回合时，引爆并受到 12 点无视格挡伤害和 5 流血。";
    protected override string T2IconPath => "res://mod/eff_burn.ctex";
    public override PowerType Type => PowerType.Debuff;

    public override async Task AfterSideTurnEnd(PlayerChoiceContext ctx, CombatSide side, IEnumerable<Creature> participants)
    {
        if (!participants.Contains(Owner) || !Owner.IsAlive)
            return;
        if (Amount > 1)
        {
            await PowerCmd.Decrement(this);
            return;
        }
        var foe = Owner;
        var applier = Applier;
        await PowerCmd.Remove(this);
        await CreatureCmd.Damage(ctx, foe, 12, ValueProp.Unpowered | ValueProp.Unblockable, applier, null, null);
        if (foe.IsAlive) await PowerCmd.Apply<BleedPower>(ctx, foe, 5, applier, null);
    }
}

public sealed class LibraryImmortalPower : PageStatusPower
{
    protected override string TitleText => "生命之粉";
    protected override string DescriptionText => "抵消一次致死打击，并回复最大生命的 {Amount}%。";
    protected override string T2IconPath => "res://mod/eff_guard.ctex";

    public override bool ShouldDie(Creature creature) => creature != Owner;

    public override async Task AfterPreventingDeath(Creature creature)
    {
        int heal = Math.Max(1, creature.MaxHp * Math.Min(50, Amount) / 100);
        await PowerCmd.Remove(this);
        await CreatureCmd.Heal(creature, heal);
    }
}

public sealed class LibraryLongArmPower : PageStatusPower
{
    protected override string TitleText => "长臂";
    protected override string DescriptionText => Abnormality_ApocalypseBird_LongArm.EffectText;
    protected override string T2IconPath => "res://mod/eff_guard.ctex";
    protected override bool IsVisibleInternal => false; // 由书页自身的图标显示说明和拦截次数。
    internal int Prevented { get; private set; }
    internal void Record() => Prevented++;

    // 只净化战斗减益。保留包围等遭遇机制、角色能力的代价以及临时属性到期时的扣回。
    internal static bool Affliction(PowerModel power) => power is WeakPower or FrailPower or
        VulnerablePower or PoisonPower or DoomPower or ConstrictPower or ConfusedPower or
        HexPower or NoBlockPower or NoDrawPower or NoEnergyGainPower or TangledPower;
}

// 在人工制品消耗层数之前拦截。修改已有层数和首次施加都走这个入口。
[HarmonyPatch(typeof(Hook), nameof(Hook.ModifyPowerAmountReceived))]
internal static class LongArmProtection
{
    private static bool Prefix(PowerModel canonicalPower, Creature target, decimal amount,
        ref decimal __result, ref IEnumerable<AbstractModel> modifiers)
    {
        if (amount <= 0 || !LibraryLongArmPower.Affliction(canonicalPower) ||
            target.GetPower<LibraryLongArmPower>() is not { } arm) return true;
        modifiers = Array.Empty<AbstractModel>();
        __result = 0;
        arm.Record();
        return false;
    }
}

public sealed class LibraryClawEdgePower : PageTurnPower
{
    protected override string TitleText => "凶残利爪";
    protected override string DescriptionText => "本回合普通攻击和斩击骰每段命中，立即施加 {Amount} 流血。";
    protected override string T2IconPath => "res://mod/eff_bleed.ctex";

    public override async Task AfterDamageGiven(PlayerChoiceContext ctx, Creature? dealer, DamageResult result,
        ValueProp props, Creature target, CardModel? source)
    {
        var victim = result.Receiver;
        if (dealer == Owner && victim.IsAlive && victim.Side != Owner.Side && props.IsPoweredAttack() &&
            result.UnblockedDamage > 0 && source?.Type == CardType.Attack &&
            (BookSignal.IsOrdinary(source) || BookSignal.ForCard(source, victim).Kind == PageDieKind.Slash))
            await PowerCmd.Apply<BleedPower>(ctx, victim, Amount, Owner, source);
    }
}

public sealed class LibraryVitalityPower : PageStatusPower
{
    protected override string TitleText => "渴望";
    protected override string DescriptionText => "这场战斗的最大生命增加 {Amount}。";
    protected override string T2IconPath => "res://mod/eff_aegis.ctex";

    public override async Task AfterCombatEnd(CombatRoom room)
    {
        var owner = Owner;
        int temp = Math.Min(Amount, owner.MaxHp - 1);
        if (temp > 0)
            await CreatureCmd.LoseMaxHp(new ThrowingPlayerChoiceContext(), owner, temp, null);
    }
}

public sealed class LibraryReprisePower : PageStatusPower
{
    protected override string TitleText => "返始咏叹调";
    protected override string DescriptionText => "返始咏叹调记住了 {Amount} 生命。";
    protected override string T2IconPath => "res://mod/eff_aegis.ctex";
}
