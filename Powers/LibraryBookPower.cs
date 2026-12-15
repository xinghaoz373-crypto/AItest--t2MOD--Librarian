using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.ValueProps;
using T2Mod.Cards;

namespace T2Mod.Powers;

internal readonly record struct BookSignal(Creature? Foe = null, CardModel? Card = null, int Value = 0,
    ValueProp Props = default, PageDieKind? Kind = null, bool Last = false)
{
    internal static bool IsOrdinary(CardModel? card) =>
        PageRuntime.EmotionRules != null && card != null &&
        card.GetType().Assembly != typeof(LorPage).Assembly && card.GetType().Assembly != PageRuntime.LibrarianAssembly;

    // 读取基础费用，临时减费和悬停预览都不改变判定。
    private static PageDieKind OrdinaryKind(CardModel card, bool defense)
    {
        int cost = card.EnergyCost.CostsX ? 2 : card.EnergyCost.Canonical;
        if (defense) return cost == 0 ? PageDieKind.Evade : PageDieKind.Guard;
        return cost switch { 0 => PageDieKind.Pierce, 1 => PageDieKind.Slash, _ => PageDieKind.Blunt };
    }

    internal static BookSignal ForBlock(CardModel card, int value = 0) =>
        new(null, card, value, ValueProp.Move, OrdinaryKind(card, true));

    internal static BookSignal ForCard(CardModel? card, Creature? foe, ValueProp props = default,
        int value = 0)
    {
        var page = card as LorPage;
        var kind = page?.ResolvingDie;
        if (kind == null && card?.Type == CardType.Attack)
            kind = IsOrdinary(card) ? OrdinaryKind(card, false) :
                KurokumoSlash.HasSlash(card) ? PageDieKind.Slash : PageDieKind.Blunt;
        return new BookSignal(foe, card, value, props, kind, page?.LastOffensiveDie ?? true);
    }
}

internal sealed class OpenBook(LibraryAbnormalityBook source, LibraryBookBadgePower badge)
{
    internal LibraryAbnormalityBook Source { get; } = source;
    internal LibraryBookBadgePower Badge { get; } = badge;
    internal int[] Progress { get; } = new int[source.Rules.Count];
    internal int[] TurnUses { get; } = new int[source.Rules.Count];
    internal int[] Attempts { get; } = new int[source.Rules.Count];
    internal int[] TotalUses { get; } = new int[source.Rules.Count];
    internal Dictionary<Creature, int> Threats { get; } = [];
    internal List<Creature> Route { get; } = [];
    internal HashSet<ModelId> Marks { get; } = [];
    internal HashSet<CardModel> MarkedCards { get; } = [];
    internal Creature? Focus;
    internal Creature? ChainTarget;
    internal CardModel? ExpressionCard;
    internal CardModel? Friend;
    internal Creature? OverrideTarget;
    internal ModelId? Memory;
    internal bool Awakened;
    internal bool Finished;
    internal int Count;
    internal int Expression;
    internal int FriendTurn;
    internal int RouteIndex;
}

public sealed class LibraryBookPower : PageStatusPower
{
    private List<OpenBook> _books = [];
    // 原版攻击牌没有“最后一骰”。只在实际结算后标记每个目标，悬停预览不消耗加成。
    private HashSet<(CardModel Card, Creature Victim)> _resolved = [];
    private bool _hitThisTurn;
    private bool _hurtThisTurn;
    private int _attacksThisTurn;
    private int _handlingStagger;
    private Dictionary<CardModel, Dictionary<Creature, int>> _hits = [];

    protected override string TitleText => "异想体书页";
    protected override string DescriptionText => "已展开 {Amount} 张异想体书页。觉醒与崩坏效果在各自的时机触发。";
    protected override string T2IconPath => "res://mod/eff_aegis.ctex";
    protected override bool IsVisibleInternal => false;

    protected override void DeepCloneFields()
    {
        base.DeepCloneFields();
        _books = [];
        _hits = [];
        _resolved = [];
    }

    internal static async Task Open(PlayerChoiceContext ctx, LibraryAbnormalityBook card)
    {
        var owner = card.Owner.Creature;
        var power = await PowerCmd.Apply<LibraryBookPower>(ctx, owner, 1, owner, card);
        if (power == null)
            return;
        var badge = await LibraryBookBadgePower.Add(ctx, card);
        if (badge == null)
            return;
        var entry = new OpenBook(card, badge);
        power._books.Add(entry);
        await power.Resolve(ctx, BookMoment.Apply, default, entry);
    }

    internal static bool Has(Creature owner, string id) =>
        owner.Powers.OfType<LibraryBookBadgePower>().Any(badge => badge.BookKey == id);

    internal bool HasNihil => Includes("NihilClown_fusion", "Greed_Eat", "QueenOfHatred_Snake",
        "KnightOfDespair_Despair", "Angry_Angry");
    internal int PolarityDifference => _books.Where(book => !book.Finished && Owner.Powers.Contains(book.Badge))
        .Sum(book => book.Source.IsBreakdown ? 1 : -1);

    private bool Includes(params string[] ids) => ids.All(id => Has(Owner, id));

    internal IEnumerable<OpenBook> EntriesFor(LibraryBookBadgePower badge)
        => _books.Where(book => book.Badge == badge && !book.Finished);

    internal static Creature? OverrideTarget(CardPlay play) => play.Player.Creature.GetPower<LibraryBookPower>()?
        ._books.FirstOrDefault(book => book.OverrideTarget is { IsAlive: true })?.OverrideTarget;

    internal static int Dice(Creature creature, BookMoment moment, BookSignal signal) =>
        creature.GetPower<LibraryBookPower>()?.Calculate(moment, signal) ?? 0;

    internal static Task Defended(PagePlay play, int block)
        => Notify(play, BookMoment.Guarded, block);

    internal static Task CounterConnected(PagePlay play, int amount)
        => Notify(play, BookMoment.CounterConnected, amount);

    private static Task Notify(PagePlay play, BookMoment moment, int value)
        => play.Self.GetPower<LibraryBookPower>()?.Resolve(play.Choice, moment,
            new BookSignal(play.Foe, play.Card, value, ValueProp.Move, play.Die.Kind)) ?? Task.CompletedTask;

    internal static async Task Staggered(PlayerChoiceContext ctx, Creature? source, Creature victim, CardModel? card)
    {
        var aura = source?.GetPower<LibraryBookPower>();
        if (aura == null || aura._handlingStagger > 0)
            return;
        aura._handlingStagger++;
        try
        {
            await aura.Resolve(ctx, BookMoment.Staggered, new BookSignal(victim, card));
        }
        finally
        {
            aura._handlingStagger--;
        }
    }

    public override Task BeforeSideTurnStart(PlayerChoiceContext ctx, CombatSide side,
        IReadOnlyList<Creature> participants, ICombatState state)
    {
        if (participants.Contains(Owner))
        {
            _hitThisTurn = false;
            _hurtThisTurn = false;
            _attacksThisTurn = 0;
            _resolved.Clear();
            _hits.Clear();
            foreach (var book in _books)
            {
                Array.Clear(book.TurnUses);
                Array.Clear(book.Attempts);
                if (book.Source.Rules.Any(r => r.Effect == BookEffect.Intruder)) book.Focus = null;
                for (int i = 0; i < book.Source.Rules.Count; i++)
                {
                    var rule = book.Source.Rules[i];
                    if ((rule.Condition == BookCondition.Focus && rule.Moment == BookMoment.Hit) ||
                        rule.Effect == BookEffect.TimberHeart ||
                        (rule.Moment == BookMoment.Setback && rule.Every > 1 && rule.Limit > 0))
                        book.Progress[i] = 0;
                }
            }
        }
        else if (side != Owner.Side)
        {
            foreach (var book in _books)
            {
                book.Threats.Clear();
                if (book.Source.Rules.Any(r => r.Effect == BookEffect.Threat)) book.Focus = null;
            }
        }
        return Task.CompletedTask;
    }

    public override Task AfterPlayerTurnStart(PlayerChoiceContext ctx, Player player)
        => player.Creature == Owner ? Resolve(ctx, BookMoment.Start, default) : Task.CompletedTask;

    public override Task AfterSideTurnStart(CombatSide side, IReadOnlyList<Creature> participants, ICombatState state)
        => side != Owner.Side ? Resolve(new ThrowingPlayerChoiceContext(), BookMoment.EnemyStart, default) :
            Task.CompletedTask;

    public override Task AfterSideTurnEnd(PlayerChoiceContext ctx, CombatSide side, IEnumerable<Creature> participants)
        => participants.Contains(Owner) ? Resolve(ctx, BookMoment.End, default) : Task.CompletedTask;

    public override async Task BeforeCardPlayed(CardPlay play)
    {
        if (play.Player.Creature != Owner || play.Card.Type != CardType.Attack)
            return;
        _attacksThisTurn++;
        _hits[play.Card] = [];
        _resolved.RemoveWhere(x => x.Card == play.Card);
        foreach (var book in _books)
        {
            book.OverrideTarget = null;
            if (book.ExpressionCard != null)
            {
                book.ExpressionCard = null;
                book.Expression = 0;
            }
        }
        await Resolve(new ThrowingPlayerChoiceContext(), BookMoment.BeforeAttack, BookSignal.ForCard(play.Card, play.Target));
    }

    public override async Task AfterCardPlayed(PlayerChoiceContext ctx, CardPlay play)
    {
        if (play.Player.Creature != Owner)
            return;
        var signal = BookSignal.ForCard(play.Card, play.Target);
        if (play.Card.Type == CardType.Attack)
        {
            if (_hits.Remove(play.Card, out var targets))
                foreach (var (target, count) in targets)
                    if (target.IsAlive)
                        await Resolve(ctx, BookMoment.AfterHits, new BookSignal(target, play.Card, count));
            await Resolve(ctx, BookMoment.Attack, signal);
            _resolved.RemoveWhere(x => x.Card == play.Card);
            foreach (var book in _books.Where(b => b.ExpressionCard == play.Card))
            {
                book.ExpressionCard = null;
                book.Expression = 0;
                book.OverrideTarget = null;
            }
        }
        await Resolve(ctx, BookMoment.Play, signal);
    }

    public override async Task AfterDamageGiven(PlayerChoiceContext ctx, Creature? dealer, DamageResult result,
        ValueProp props, Creature target, CardModel? cardSource)
    {
        var victim = result.Receiver;
        if (dealer != Owner || victim.Side == Owner.Side)
            return;
        if (props.IsPoweredAttack())
        {
            if (result.UnblockedDamage > 0)
            {
                _hitThisTurn = true;
                if (cardSource != null && _hits.TryGetValue(cardSource, out var byTarget))
                    byTarget[victim] = byTarget.GetValueOrDefault(victim) + 1;
                await Resolve(ctx, BookMoment.Hit, BookSignal.ForCard(cardSource, victim, props, result.UnblockedDamage));
            }
            else if (result.BlockedDamage > 0)
            {
                var miss = BookSignal.ForCard(cardSource, victim, props, result.BlockedDamage);
                await Resolve(ctx, BookMoment.Miss, miss);
                await Resolve(ctx, BookMoment.Setback, miss);
            }
            if (cardSource != null && _hits.ContainsKey(cardSource))
                _resolved.Add((cardSource, victim));
        }
        if (result.WasTargetKilled && victim.IsDead)
            await Resolve(ctx, BookMoment.Kill, BookSignal.ForCard(cardSource, victim, props, result.UnblockedDamage));
    }

    public override async Task AfterDamageReceived(PlayerChoiceContext ctx, Creature target, DamageResult result,
        ValueProp props, Creature? dealer, CardModel? cardSource)
    {
        var victim = result.Receiver;
        if (victim.Side != Owner.Side)
            return;
        var signal = BookSignal.ForCard(cardSource, dealer, props, result.UnblockedDamage);
        if (result.UnblockedDamage > 0 && victim == Owner)
        {
            _hurtThisTurn = true;
            await Resolve(ctx, BookMoment.Hurt, signal);
            if (props.IsPoweredAttack() && dealer != null && dealer.Side != Owner.Side)
                await Resolve(ctx, BookMoment.Setback, signal);
        }
        else if (result.UnblockedDamage > 0 && props.IsPoweredAttack())
            await Resolve(ctx, BookMoment.AllyHurt, signal);
        else if (result.BlockedDamage > 0 && result.UnblockedDamage == 0 && dealer?.Side != Owner.Side &&
                 props.IsPoweredAttack())
        {
            if (victim == Owner)
                await Resolve(ctx, BookMoment.Blocked, signal with { Value = result.BlockedDamage });
            await Resolve(ctx, BookMoment.BlockParty, signal with { Value = result.BlockedDamage });
        }
    }

    public override Task AfterDeath(PlayerChoiceContext ctx, Creature dead, CardModel? source,
        bool prevented, float animationLength)
        => prevented || dead.Side != Owner.Side ? Task.CompletedTask : Resolve(ctx,
            dead == Owner ? BookMoment.Death : BookMoment.AllyDeath, new BookSignal(dead, source));

    // 玩家在 AfterCombatVictory 之前就会失去所有能力。胜利时先在 AfterCombatEnd 结算。
    public override Task AfterCombatEnd(CombatRoom room)
        => Resolve(new ThrowingPlayerChoiceContext(), BookMoment.Victory, default);

    public override decimal ModifyDamageAdditive(Creature? target, decimal amount, ValueProp props,
        Creature? dealer, CardModel? source, CardPlay? play)
    {
        int bonus = 0;
        if (dealer == Owner && props.IsPoweredAttack())
        {
            var signal = BookSignal.ForCard(source, target, props);
            bonus += Calculate(BookMoment.DamageMod, signal);
            if (BookSignal.IsOrdinary(source) && source!.Type == CardType.Attack)
                bonus += Calculate(BookMoment.Offense, signal);
        }
        if (target == Owner && dealer != Owner)
            bonus += Calculate(BookMoment.HurtMod, BookSignal.ForCard(source, dealer, props));
        return bonus;
    }

    public override decimal ModifyDamageMultiplicative(Creature? target, decimal amount, ValueProp props,
        Creature? dealer, CardModel? source, CardPlay? play)
    {
        decimal scale = 1m;
        if (dealer == Owner && props.IsPoweredAttack())
            scale *= Multiplier(BookMoment.DamageScale, BookSignal.ForCard(source, target, props));
        if (target == Owner && dealer != Owner)
            scale *= Multiplier(BookMoment.HurtScale, BookSignal.ForCard(source, dealer, props));
        return scale;
    }

    public override decimal ModifyBlockAdditive(Creature target, decimal amount, ValueProp props,
        CardModel? source, CardPlay? play)
    {
        if (target != Owner || !props.IsPoweredCardOrMonsterMoveBlock()) return 0;
        var card = source ?? play?.Card;
        int bonus = Calculate(BookMoment.BlockMod, BookSignal.ForCard(card, null, props));
        return BookSignal.IsOrdinary(card) ? bonus + Calculate(BookMoment.Defense, BookSignal.ForBlock(card!)) : bonus;
    }

    public override Task AfterBlockGained(Creature creature, decimal amount, ValueProp props, CardModel? cardSource)
    {
        if (creature != Owner || amount <= 0 || !props.IsPoweredCardOrMonsterMoveBlock() ||
            !BookSignal.IsOrdinary(cardSource)) return Task.CompletedTask;
        return Resolve(new ThrowingPlayerChoiceContext(), BookMoment.Guarded, BookSignal.ForBlock(cardSource!, (int)amount));
    }

    public override decimal ModifyBlockMultiplicative(Creature target, decimal amount, ValueProp props,
        CardModel? source, CardPlay? play)
        => target == Owner && props.IsPoweredCardOrMonsterMoveBlock()
            ? Multiplier(BookMoment.BlockScale, BookSignal.ForCard(source ?? play?.Card, null, props)) : 1m;

    public override bool TryModifyEnergyCostInCombat(CardModel card, decimal originalCost, out decimal modifiedCost)
    {
        int increase = card.Owner.Creature == Owner ? Calculate(BookMoment.Cost, BookSignal.ForCard(card, null)) : 0;
        modifiedCost = Math.Max(0m, originalCost + increase);
        return increase != 0;
    }

    internal IEnumerable<Creature> Enemies => Owner.CombatState?.GetOpponentsOf(Owner).Where(e => e.IsAlive && e.IsHittable) ?? [];
    internal IEnumerable<Creature> Team => Owner.CombatState?.GetTeammatesOf(Owner).Where(e => e.IsAlive && e.Player != null) ?? [Owner];

    private IEnumerable<(OpenBook Book, BookRule Rule, int Index)> Rules(BookMoment moment, BookSignal signal)
    {
        foreach (var book in _books.ToArray())
        {
            if (book.Source == signal.Card && moment != BookMoment.Apply || book.Finished ||
                !Owner.Powers.Contains(book.Badge))
                continue;
            for (int i = 0; i < book.Source.Rules.Count; i++)
            {
                var rule = book.Source.Rules[i];
                if (rule.Moment == moment && Matches(book, rule, signal))
                    yield return (book, rule, i);
            }
        }
    }

    private int Calculate(BookMoment moment, BookSignal signal) => Rules(moment, signal).Sum(pair => pair.Rule.Effect switch
    {
        BookEffect.Expression => pair.Book.ExpressionCard == null || pair.Book.ExpressionCard == signal.Card ? pair.Book.Expression : 0,
        BookEffect.Defenders => pair.Rule.Amount * (signal.Card is LorPage page ? page.DefenseDice : 1),
        BookEffect.SpeedDelta => signal.Foe == null ? 0 : Math.Clamp(Math.Max(
            PageCombat.Speed(Owner) - PageCombat.Speed(signal.Foe),
            BookSignal.IsOrdinary(signal.Card) ? Owner.Player?.PlayerCombatState?.Energy ?? 0 : 0), 0, pair.Rule.Amount),
        BookEffect.Streak => Math.Min(pair.Rule.Amount, pair.Book.Count),
        BookEffect.MatchPower => signal.Card != null && pair.Book.Marks.Contains(signal.Card.Id) ? pair.Book.Count : 0,
        _ => pair.Rule.Amount,
    });

    private decimal Multiplier(BookMoment moment, BookSignal signal)
        => Rules(moment, signal).Aggregate(1m, (value, pair) => value * pair.Rule.Amount / 100m);

    internal static bool Impaired(Creature foe) => PageCombat.IsStaggered(foe) ||
        foe.HasPower<WeakPower>() || foe.HasPower<VulnerablePower>() || foe.HasPower<PoisonPower>();

    private bool Matches(OpenBook entry, BookRule rule, BookSignal signal)
    {
        var foe = signal.Foe;
        bool single = signal.Card?.TargetType != TargetType.AllEnemies;
        bool focused = foe != null && foe == entry.Focus;
        bool ordinary = BookSignal.IsOrdinary(signal.Card);
        bool basic = ordinary && signal.Card is { Rarity: CardRarity.Basic, Type: CardType.Attack };
        bool bleeding = foe != null && (foe.HasPower<BleedPower>() || foe.HasPower<PoisonPower>() ||
            foe.HasPower<WeakPower>() || foe.HasPower<VulnerablePower>());
        bool finishing = ordinary ? signal.Card!.Type == CardType.Attack &&
            (foe == null || !_resolved.Contains((signal.Card, foe))) : signal.Last;
        int attackIndex = _attacksThisTurn + (signal.Card != null && !_hits.ContainsKey(signal.Card) ? 1 : 0);
        var energy = Owner.Player?.PlayerCombatState;
        return rule.Condition switch
        {
            BookCondition.Always => true,
            BookCondition.Ordinary => ordinary,
            BookCondition.Heavy => basic || signal.Kind == PageDieKind.Blunt,
            BookCondition.OrdinarySlash => ordinary && single && signal.Kind == PageDieKind.Slash,
            BookCondition.OrdinaryPressure => ordinary && foe != null && Impaired(foe),
            BookCondition.OrdinaryIncoming => ordinary && foe?.Monster?.NextMove?.Intents.Any(i => i is AttackIntent) == true,
            BookCondition.OrdinaryAoe => ordinary && !single,
            BookCondition.Evasive => signal.Kind == PageDieKind.Evade || ordinary,
            BookCondition.NativeHurt => Owner.Player is { } hero && PageRuntime.IsLibrarian?.Invoke(hero) != true &&
                signal.Props.IsPoweredAttack() && foe != null && foe.Side != Owner.Side,
            BookCondition.SameFoe => foe != null,
            BookCondition.AwakenedHit => entry.Awakened && signal.Props.IsPoweredAttack() &&
                foe != null && foe.Side != Owner.Side,
            BookCondition.NeedsMeal => entry.Count == 0,
            BookCondition.NeedsMemory => entry.Memory == null,
            BookCondition.SkillBlock => signal.Card?.Type == CardType.Skill,
            BookCondition.OpenHand => energy?.Hand.Cards.Count > 0,
            BookCondition.AttackOrSkill => signal.Card?.Type is CardType.Attack or CardType.Skill,
            BookCondition.Awakened => entry.Awakened,
            BookCondition.BaptismCard => (signal.Card is LorPage baptism && baptism.SourceId is 1100019 or 1100020)
                || (ordinary && signal.Card!.Type == CardType.Skill),
            BookCondition.BirdComplete => Includes("ApocalypseBird_BigEye", "ApocalypseBird_SmallPeak", "ApocalypseBird_LongArm"),
            BookCondition.Bleeding => bleeding || signal.Card?.Type == CardType.Attack,
            BookCondition.Blunt => !ordinary && signal.Kind == PageDieKind.Blunt,
            BookCondition.Bound => foe != null && (foe.HasPower<IndexBindPower>() || foe.HasPower<IndexStrengthLossPower>()
                || foe.HasPower<WeakPower>() || foe.HasPower<VulnerablePower>()),
            BookCondition.Burning => foe?.HasPower<BurnPower>() == true,
            BookCondition.EnemyAttacks => foe?.Monster?.NextMove?.Intents.Any(i => i is AttackIntent) == true,
            BookCondition.EnemyIdle => foe?.Monster?.NextMove?.Intents.All(i => i is not AttackIntent) == true,
            BookCondition.EnemyDebuffed => foe?.Powers.Any(p => p.TypeForCurrentAmount == PowerType.Debuff) == true,
            BookCondition.EnemyInjured => foe != null && foe.CurrentHp < foe.MaxHp,
            BookCondition.EnemyHalf => IsBelow(foe, 50),
            BookCondition.EnemyLow => IsBelow(foe, rule.Threshold),
            BookCondition.Energy => energy?.Energy >= rule.Threshold,
            BookCondition.FullEnergy => energy != null && energy.Energy >= energy.MaxEnergy,
            BookCondition.Evade => signal.Kind == PageDieKind.Evade,
            BookCondition.Guard => signal.Kind == PageDieKind.Guard,
            BookCondition.FirstLast => attackIndex == 1 && finishing,
            BookCondition.Focus => focused,
            BookCondition.FocusedPierce => focused && (ordinary || signal.Kind == PageDieKind.Pierce),
            BookCondition.HasBaptism => Has(Owner, "WhiteNight_Bless"),
            BookCondition.HasDebuff => Owner.Powers.Any(p => p.TypeForCurrentAmount == PowerType.Debuff),
            BookCondition.LastDie => finishing,
            BookCondition.Lowest => foe != null && Enemies.All(e => e.CurrentHp >= foe.CurrentHp),
            BookCondition.LowHp => IsBelow(Owner, rule.Threshold),
            BookCondition.OutcomeAtLeast => signal.Value >= rule.Threshold,
            BookCondition.NoHit => !_hitThisTurn,
            BookCondition.NoHurt => !_hurtThisTurn,
            BookCondition.NihilComplete => HasNihil,
            BookCondition.Pierce => !ordinary && signal.Kind == PageDieKind.Pierce,
            BookCondition.PlainBlock => signal.Card != null && signal.Card is not LorPage { ResolvingDie: PageDieKind.Guard or PageDieKind.Evade },
            BookCondition.Powered => signal.Props.IsPoweredAttack() && foe != null && foe.Side != Owner.Side,
            BookCondition.RicherFoe => foe?.Monster?.NextMove?.Intents.OfType<AttackIntent>()
                .Any(i => (i.DamageCalc?.Invoke() ?? 0m) > (energy?.Energy ?? 0) * 3) == true,
            BookCondition.Route => entry.Route.Count > entry.RouteIndex && foe == entry.Route[entry.RouteIndex],
            BookCondition.SameTarget => single && foe != null,
            BookCondition.Single => single,
            BookCondition.SingleBleeding => single && (bleeding || IsBelow(foe, 50)),
            BookCondition.SingleBlunt => single && (basic || signal.Kind == PageDieKind.Blunt),
            BookCondition.SingleHighest => single && foe != null && Enemies.All(e => e.CurrentHp <= foe.CurrentHp),
            BookCondition.SinglePierce => single && (basic || signal.Kind == PageDieKind.Pierce),
            BookCondition.SingleSlash => single && signal.Kind == PageDieKind.Slash,
            BookCondition.SingleStaggered => single && foe != null && Impaired(foe),
            BookCondition.Slash => signal.Kind == PageDieKind.Slash,
            BookCondition.Slower => foe != null && PageCombat.Speed(Owner) < PageCombat.Speed(foe),
            BookCondition.Solo => Team.Count() == 1,
            BookCondition.TeamBooks => Team.All(e => e.HasPower<LibraryBookPower>() || e.HasPower<JudgementBookPower>()
                || e.HasPower<BloodObsessionBookPower>() || e.HasPower<SeventhBulletBookPower>()),
            BookCondition.Unfused => !HasNihil,
            BookCondition.WhiteNight => Owner.GetPower<LibrarySynchronizationPower>()?.Form == 3 || IsBelow(Owner, 50),
            _ => false,
        };
    }

    private static bool IsBelow(Creature? creature, int percent)
        => creature != null && creature.CurrentHp * 100L <= creature.MaxHp * (long)percent;

    private async Task Resolve(PlayerChoiceContext ctx, BookMoment moment, BookSignal signal, OpenBook? only = null)
    {
        if (Owner.IsDead && moment is not BookMoment.Death)
            return;
        if (moment == BookMoment.Guarded && (signal.Foe is not { IsAlive: true, IsHittable: true } || signal.Foe.Side == Owner.Side))
            signal = signal with { Foe = Enemies.FirstOrDefault() };
        foreach (var (book, rule, index) in Rules(moment, signal))
        {
            if (only != null && book != only)
                continue;
            if (rule.Target == BookTarget.Foe && signal.Foe == null)
                continue;
            if ((rule.Limit > 0 && book.Attempts[index] >= rule.Limit) ||
                (rule.Limit < 0 && book.TotalUses[index] >= -rule.Limit))
                continue;
            if (rule.Condition is BookCondition.SameTarget or BookCondition.SameFoe && book.ChainTarget != signal.Foe)
            {
                book.ChainTarget = signal.Foe;
                for (int i = 0; i < book.Source.Rules.Count; i++)
                    if (book.Source.Rules[i].Condition == rule.Condition) book.Progress[i] = 0;
            }
            int times = CountTriggers(book, rule, index, signal.Value);
            if (rule.Limit > 0)
                times = Math.Min(times, rule.Limit - book.TurnUses[index]);
            if (times == 0) continue;
            book.Attempts[index] += times;
            if (rule.Chance < 100 && Owner.Player!.RunState.Rng.CombatCardGeneration.NextInt(100) >= rule.Chance)
                continue;

            book.TotalUses[index] += times;
            book.TurnUses[index] += times;
            var targets = SelectTargets(rule.Target, signal.Foe).ToArray();
            foreach (var target in targets)
            {
                var frame = new BookFrame(this, book, ctx, signal, target);
                if (rule.Delay > 0)
                    await LibraryBookQueuePower.Queue(frame, rule.Effect, rule.Amount * times);
                else
                    for (int n = 0; n < times; n++)
                        await LibraryBookEffects.Execute(frame, rule.Effect, rule.Amount);
            }
            if (book.Finished && _books.Remove(book) && Owner.Powers.Contains(book.Badge))
                await PowerCmd.Decrement(book.Badge);
        }
    }

    private static int CountTriggers(OpenBook book, BookRule rule, int index, int value)
    {
        if (rule.Moment == BookMoment.AfterHits)
            return value >= rule.Threshold ? 1 : 0;
        if (rule.Threshold > 0 && rule.Effect is BookEffect.WoundRally or BookEffect.Petal or BookEffect.WolfClaw
            or BookEffect.TimberHeart)
        {
            int accumulated = book.Progress[index] + value;
            book.Progress[index] = accumulated % rule.Threshold;
            return accumulated / rule.Threshold;
        }
        if (rule.Every == 1)
            return 1;
        return ++book.Progress[index] % rule.Every == 0 ? 1 : 0;
    }

    private IEnumerable<Creature> SelectTargets(BookTarget target, Creature? foe) => target switch
    {
        BookTarget.Foe => foe == null ? [] : [foe],
        BookTarget.Foes => Enemies,
        BookTarget.RandomFoe => Pick(Enemies),
        BookTarget.Team => Team,
        BookTarget.WeakAlly => Team.OrderBy(e => (double)e.CurrentHp / e.MaxHp).Take(1),
        BookTarget.Others => Team.Where(e => e != Owner).Concat(Enemies),
        _ => [Owner],
    };

    internal Creature[] Pick(IEnumerable<Creature> candidates)
    {
        var pool = candidates.ToArray();
        return pool.Length < 2 ? pool : [Owner.Player!.RunState.Rng.CombatCardGeneration.NextItem(pool)!];
    }
}
