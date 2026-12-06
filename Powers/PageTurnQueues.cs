using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using T2Mod.Cards;

namespace T2Mod.Powers;

public sealed class PagePendingPower : PageStatusPower
{
    private sealed record Scheduled(LorPage Card, Creature? Enemy, PageAction Action,
        int Amount, int Turns, int Remaining);

    private List<Scheduled> _queue = [];
    private List<Scheduled> _ready = [];

    protected override string TitleText => "下一幕";
    protected override string DescriptionText => "有已预约的书页效果，将在你的回合开始时生效。状态先结算，抽牌、回能和减费等在抽完起手牌后结算。";
    protected override string T2IconPath => "res://mod/eff_aegis.ctex";
    internal override string LiveDetails => string.Join("\n",
        _ready.Select(effect => Line(effect, "本幕开始")).Concat(_queue.Select(effect => Line(effect,
            effect.Turns <= 1 ? "下一幕开始" : $"还有 {effect.Turns} 个自己的回合"))));

    private static string Line(Scheduled effect, string when) =>
        $"{effect.Card.Title} · {when} · " +
        PageRuleText.Applied(new PageRule(PageTiming.Use, effect.Action, effect.Amount)) +
        (effect.Remaining > 1 ? $"（余 {effect.Remaining} 次）" : "");

    protected override void DeepCloneFields()
    {
        base.DeepCloneFields();
        _queue = [.. _queue];
        _ready = [.. _ready];
    }

    internal static async Task Queue(PagePlay state, Creature recipient, PageAction action, int amount,
        int turns, int repeat)
    {
        if (!recipient.IsAlive || amount == 0 || repeat <= 0)
            return;

        var pending = recipient.GetPower<PagePendingPower>();
        bool existing = pending != null;
        pending ??= await PageCombat.Apply<PagePendingPower>(state, recipient, 1, silent: true);
        if (pending == null)
            return;
        pending._queue.Add(new Scheduled(state.Card, state.Foe, action, amount, turns, repeat));
        if (existing)
            await PowerCmd.ModifyAmount(state.Choice, pending, 1, state.Self, null, silent: true);
    }

    public override Task BeforeSideTurnStart(PlayerChoiceContext choiceContext, CombatSide side,
        IReadOnlyList<Creature> participants, ICombatState combatState)
    {
        if (!participants.Contains(Owner) || Owner.IsDead)
            return Task.CompletedTask;

        var due = _queue.Where(effect => effect.Turns <= 1).ToArray();
        _queue = _queue.Where(effect => effect.Turns > 1)
            .Select(effect => effect with { Turns = effect.Turns - 1 }).ToList();
        _queue.AddRange(due.Where(effect => effect.Remaining > 1)
            .Select(effect => effect with { Turns = 1, Remaining = effect.Remaining - 1 }));
        _ready.AddRange(due);
        return Task.CompletedTask;
    }

    public override Task BeforeHandDraw(Player player, PlayerChoiceContext choiceContext, ICombatState combatState)
        => player.Creature == Owner ? ResolveReady(choiceContext, afterDraw: false) : Task.CompletedTask;

    public override Task AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)
        => player.Creature == Owner ? ResolveReady(choiceContext, afterDraw: true) : Task.CompletedTask;

    public override Task AfterSideTurnStart(CombatSide side, IReadOnlyList<Creature> participants,
        ICombatState combatState)
        => Owner.Player == null && participants.Contains(Owner)
            ? ResolveReady(new ThrowingPlayerChoiceContext(), afterDraw: false)
            : Task.CompletedTask;

    private async Task ResolveReady(PlayerChoiceContext choice, bool afterDraw)
    {
        var owner = Owner;
        var due = _ready.Where(effect => (owner.Player != null && NeedsDrawnHand(effect.Action)) == afterDraw).ToArray();
        foreach (var effect in due)
            _ready.Remove(effect);

        foreach (var effect in due)
        {
            var state = new PagePlay(effect.Card, choice, null, effect.Enemy);
            await PageCombat.ApplyImmediate(state, owner, effect.Action, effect.Amount);
            PageResolutionPower.AddLine(state, $"{owner.Name} · 下一幕触发 · " +
                PageRuleText.Applied(new PageRule(PageTiming.Use, effect.Action, effect.Amount)));
            await PageResolutionPower.Publish(state);
        }
        await UpdateCount(choice, owner);
    }

    private static bool NeedsDrawnHand(PageAction action)
        => action is PageAction.Energy or PageAction.Draw or PageAction.HandDiscount
            or PageAction.FetchCopies or PageAction.CreateFree;

    private Task UpdateCount(PlayerChoiceContext context, Creature owner)
    {
        int amount = _queue.Count + _ready.Count;
        return amount == 0 ? PowerCmd.Remove(this)
             : amount == Amount ? Task.CompletedTask
             : PowerCmd.ModifyAmount(context, this, amount - Amount, owner, null, silent: true);
    }
}

public sealed class PageCounterPower : PageStatusPower
{
    private sealed record Counter(LorPage Page, PageDie Die, int Amount);
    private List<Counter> _dice = [];

    protected override string TitleText => "反击骰";
    protected override string DescriptionText => "每段敌方攻击按队列消耗一颗反击骰。进攻反击直接攻击来袭者，防御反击先降低来袭伤害。你的下回合开始时清除剩余反击。";
    protected override string T2IconPath => "res://mod/eff_endurance.ctex";
    internal override string LiveDetails => string.Join("\n", _dice.Select((counter, i) =>
    {
        var type = PageRuleText.DieName(counter.Die.Kind);
        var effect = counter.Die.IsAttack ? $"{type} {counter.Amount} 点伤害" : $"来袭伤害 −{counter.Amount}";
        var rules = counter.Die.Rules.Select(rule => PageRuleText.Describe(rule, style: counter.Page.ContextFor(counter.Die)));
        return $"{i + 1}. {counter.Page.Title} · {effect}" +
               (counter.Die.Rules.Length > 0 ? "，" + string.Join("，", rules) : "");
    }));

    protected override void DeepCloneFields()
    {
        base.DeepCloneFields();
        _dice = [.. _dice];
    }

    internal static async Task Arm(PagePlay state, PageDie die, int amount)
    {
        var counter = await PageCombat.Apply<PageCounterPower>(state, state.Self, 1, silent: true);
        int bonus = LibraryBookPower.Dice(state.Self, BookMoment.CounterPower,
            new BookSignal(state.Focus, state.Card, amount, ValueProp.Move, die.Kind));
        counter?._dice.Add(new Counter(state.Card, die, Math.Max(1, amount + state.PageBonus + bonus)));
    }

    private bool IsEnemyAttack(Creature? target, Creature? dealer, ValueProp props)
        => target == Owner && dealer is { IsAlive: true } && dealer.Side != Owner.Side && props.IsPoweredAttack();

    public override decimal ModifyDamageAdditive(Creature? target, decimal amount, ValueProp props,
        Creature? dealer, CardModel? cardSource, CardPlay? cardPlay)
        => _dice.FirstOrDefault() is { Die.IsAttack: false } die && IsEnemyAttack(target, dealer, props)
            ? -die.Amount : 0;

    public override async Task AfterDamageReceived(PlayerChoiceContext choiceContext, Creature target,
        DamageResult result, ValueProp props, Creature? dealer, CardModel? cardSource)
    {
        if (!IsEnemyAttack(target, dealer, props) || Owner.IsDead || _dice.Count == 0)
            return;
        var next = _dice[0];
        _dice.RemoveAt(0);
        await PowerCmd.Decrement(this);

        var actor = dealer!;
        var page = new PagePlay(next.Page, choiceContext, null, actor) { Die = next.Die };
        await PageCombat.ApplyRules(page, next.Die.Rules, PageTiming.Roll);
        int power = Math.Max(1, next.Amount + page.DieBonus);
        if (!next.Die.IsAttack)
        {
            PageResolutionPower.AddLine(page, $"防御反击 · 降低{actor.Name}这段攻击伤害 {next.Amount} 点");
            await PageCombat.ApplyRules(page, next.Die.Rules, PageTiming.Win);
            await PageCombat.ApplyRules(page, next.Die.Rules, PageTiming.Defend);
            await LibraryBookPower.CounterConnected(page, next.Amount);
        }
        else if (actor.IsAlive)
        {
            bool connected = false;
            for (int count = 0; count <= page.Repeats && actor.IsAlive; count++)
            {
                int hit = await next.Page.Strike(page, actor, next.Die.Kind, power + page.PageBonus);
                page.LastDamage = hit;
                connected |= hit > 0;
                PageResolutionPower.AddLine(page, $"进攻反击 · {actor.Name} · 实际造成 {hit} 点伤害");
                if (hit > 0)
                    await PageCombat.ApplyRules(page, next.Die.Rules, PageTiming.Hit);
            }
            await PageCombat.ApplyRules(page, next.Die.Rules, connected ? PageTiming.Win : PageTiming.Lose);
            if (connected) await LibraryBookPower.CounterConnected(page, power);
        }
        await PageResolutionPower.Publish(page);
    }

    public override Task BeforeSideTurnStart(PlayerChoiceContext choiceContext, CombatSide side,
        IReadOnlyList<Creature> participants, ICombatState combatState)
        => participants.Contains(Owner) ? PowerCmd.Remove(this) : Task.CompletedTask;
}
