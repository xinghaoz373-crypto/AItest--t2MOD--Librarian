using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Models;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.ValueProps;
using T2Mod.Cards;
using T2Mod.Characters.KeyPages;
using T2Mod.Relics;

namespace T2Mod.Powers;

internal readonly record struct KeySignal(Creature? Target = null, CardModel? Card = null, int Value = 0,
    PowerModel? Power = null);

public sealed class KeyPageStatusPower : PageStatusPower
{
    private sealed class UseState(KeyPassive passive, KeyRule rule)
    {
        internal KeyPassive Passive { get; } = passive;
        internal KeyRule Rule { get; } = rule;
        internal int Seen;
        internal int RoundUses;
        internal int BattleUses;
        internal readonly Dictionary<Creature, int> TargetUses = [];

        internal bool CanUse(Creature? target) => Rule.Limit == 0 ||
            (Rule.PerTarget && target != null ? TargetUses.GetValueOrDefault(target) : RoundUses) < Rule.Limit;

        internal void Commit(Creature? target)
        {
            RoundUses++;
            BattleUses++;
            if (Rule.PerTarget && target != null) TargetUses[target] = TargetUses.GetValueOrDefault(target) + 1;
        }

        internal void NextRound()
        {
            RoundUses = 0;
            TargetUses.Clear();
        }
    }

    private Dictionary<KeyTrigger, UseState[]>? _rules;
    private KeyPassive[] _passives = [];
    private HashSet<ModelId> _playedNames = [];
    private List<(KeyEffect Effect, int Amount)> _pending = [];
    private Dictionary<Creature, int> _teamDamage = [];
    private Dictionary<Creature, int> _sparks = [];
    private HashSet<CardModel> _burnMarked = [];
    private int _round;
    private int _played;
    private int _attacks;
    private int _rangedAttacks;
    private int _attackSegments;
    private int _defenseSegments;
    private int _startingTeam;
    private int _lostAllies;
    private int _wounds;
    private int _staggerClears;
    private int _healedByBlood;
    private int _bonusNextHit;
    private int _ammoAtEnd;
    private int _lastStanceRound = -5;
    private int _stance = -1;
    private PageDieKind? _directiveDie;
    private CardModel? _current;
    private Creature? _lastFoe;
    private Creature? _pastHurtAlly;
    private Creature? _marked;
    private UseState? _revive;
    private bool _newCard;
    private bool _coreProtectionUsed;
    private bool _hitMe;
    private bool _unblockedMe;
    private bool _discarded;
    private bool _charged;
    private bool _spent;
    private bool _staggered;
    private bool _hitMeLast;
    private bool _discardedLast;
    private bool _chargedLast;
    private bool _spentLast;
    private bool _staggeredLast;
    private bool _usedDirective;

    internal CustomKeyPageRelic? Relic => Owner.Player?.GetRelic<CustomKeyPageRelic>();
    internal KeyPage? Page => Relic?.Page;
    internal Player Player => Owner.Player!;
    internal int Round => _round;
    internal int Stance => _stance;
    internal bool CanSwitch => _stance >= 0 && _round - _lastStanceRound >= 2;
    internal bool CanUseDirective => !_usedDirective;
    internal int SmokeRate => Trait(KeyEffect.SmokeSkin);
    internal int ChargeCapacity => Math.Max(ChargePower.MaxStacks, Trait(KeyEffect.ChargeCap));
    internal IEnumerable<Creature> Team => Owner.CombatState?.GetTeammatesOf(Owner).Where(unit => unit.IsAlive) ?? [Owner];
    internal IEnumerable<Creature> Enemies => Owner.CombatState?.HittableEnemies.Where(unit => unit.IsAlive) ?? [];

    protected override string TitleText => "核心书页";
    protected override string DescriptionText => "查看所选核心书页、已装备被动、动态进度与预定效果。点击本图标或顶栏遗物可展开完整列表。";
    protected override string T2IconPath => "res://mod/eff_aegis.ctex";
    public override bool ShouldPlayVfx => false;

    private void LoadRules()
    {
        if (_rules != null || Page is not { } page || Relic is not { } relic) return;
        _passives = KeyPageCatalog.Equipped(page, relic.Transfers);
        _rules = _passives.SelectMany(passive => passive.Rules.Select(rule => new UseState(passive, rule)))
            .GroupBy(state => state.Rule.Trigger).ToDictionary(group => group.Key, group => group.ToArray());
    }

    private UseState[] At(KeyTrigger trigger)
    {
        LoadRules();
        return _rules?.GetValueOrDefault(trigger) ?? [];
    }

    private int Trait(KeyEffect effect) => At(KeyTrigger.Trait).Where(use => use.Rule.Effect == effect)
        .Select(use => use.Rule.Amount).DefaultIfEmpty().Max();

    internal int BonusSpeed
    {
        get
        {
            var rules = At(KeyTrigger.Speed).Where(state => Matches(state.Rule.When, default)).ToArray();
            int speedTier = rules.Where(state => state.Rule.Effect == KeyEffect.Value)
                .Select(state => state.Rule.Amount).DefaultIfEmpty().Max();
            return (Page?.SpeedBonus ?? 0) + speedTier + rules.Where(state => state.Rule.Effect == KeyEffect.Dash)
                .Sum(state => state.Rule.Amount);
        }
    }

    internal static int MassBoost(Creature owner, Creature foe, CardModel card) =>
        owner.GetPower<KeyPageStatusPower>() is { } power
            ? power.Bonuses(KeyTrigger.MassScore, new KeySignal(foe, card)).Sum(use => use.Rule.Amount) : 0;

    internal override string? LiveDetails
    {
        get
        {
            if (Page is not { } page) return null;
            LoadRules();
            var lines = new List<string> { $"【{page.Title}】", page.CombatSummary };
            if (_stance >= 0) lines.Add($"当前架势 · {StanceName(_stance)}。" + (CanSwitch ? "可切换。" : $"再过 {2 - (_round - _lastStanceRound)} 回合可切换。"));
            if (_directiveDie is { } die) lines.Add($"本回合指令 · {PageRuleText.DieName(die)}每段 +1。");
            if (_bonusNextHit > 0) lines.Add($"下张攻击的首段伤害 +{_bonusNextHit}。");
            if (_marked is { IsAlive: true }) lines.Add($"收尾标记 · {_marked.Name}。");
            if (_burnMarked.Count > 0) lines.Add("烽火标记 · " + string.Join("、", _burnMarked.Select(card => card.Title)));
            if (_pending.Count > 0) lines.Add("下回合 · " + string.Join("、", _pending.Select(entry => KeyPageEffects.PendingText(entry.Effect, entry.Amount))));
            var featured = _passives.Take(7).Select(passive => $"{passive.Title} · {passive.Effect}" + Progress(passive));
            lines.AddRange(featured);
            if (_passives.Length > 7) lines.Add($"另有 {_passives.Length - 7} 项被动，点击顶栏遗物可逐项查看。");
            return string.Join("\n", lines);
        }
    }

    internal string Progress(KeyPassive passive)
    {
        LoadRules();
        if (_rules == null) return "";
        var counters = _rules.Values.SelectMany(group => group).Where(state => state.Passive == passive)
            .Where(state => state.Rule.Every > 1 || state.Rule.Limit > 0 && !state.Rule.PerTarget || state.Rule.Battle > 0)
            .Select(state => state.Rule.Every > 1 ? $"进度 {state.Seen % state.Rule.Every}/{state.Rule.Every}" :
                state.Rule.Battle > 0 ? $"本场 {BattleUses(state)}/{state.Rule.Battle}" : $"本轮 {state.RoundUses}/{state.Rule.Limit}")
            .Distinct().ToArray();
        return counters.Length == 0 ? "" : "\n" + string.Join(" · ", counters);
    }

    protected override void DeepCloneFields()
    {
        base.DeepCloneFields();
        _rules = null;
        _passives = [];
        _playedNames = [];
        _pending = [];
        _teamDamage = [];
        _sparks = [];
        _burnMarked = [];
    }

    public override Task BeforeSideTurnStart(PlayerChoiceContext ctx, CombatSide side, IReadOnlyList<Creature> participants, ICombatState state)
    {
        if (!participants.Contains(Owner)) return Task.CompletedTask;
        _round++;
        LoadRules();
        if (_round == 1) _startingTeam = Team.Count();
        _pastHurtAlly = _teamDamage.Where(pair => pair.Key.IsAlive).OrderByDescending(pair => pair.Value)
            .Select(pair => pair.Key).FirstOrDefault();
        _teamDamage.Clear();
        _played = _attacks = _rangedAttacks = _attackSegments = _defenseSegments = _healedByBlood = 0;
        _hitMeLast = _hitMe;
        _discardedLast = _discarded;
        _chargedLast = _charged;
        _spentLast = _spent;
        _staggeredLast = _staggered;
        _hitMe = _unblockedMe = _discarded = _charged = _spent = _staggered = _coreProtectionUsed = _usedDirective = false;
        _lastFoe = null;
        _burnMarked.Clear();
        foreach (var target in _sparks.Keys.Where(target => !target.IsAlive || _sparks[target] < _round).ToArray())
            _sparks.Remove(target);
        if (_rules != null)
            foreach (var use in _rules.Values.SelectMany(group => group)) use.NextRound();
        return Task.CompletedTask;
    }

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext ctx, Player player)
    {
        if (player.Creature != Owner || Page is not { } page) return;
        if (_round == 1)
        {
            await CreatureCmd.GainBlock(Owner, page.OpeningBlock, ValueProp.Unpowered, null, fast: true);
            await Dispatch(ctx, KeyTrigger.Opening);
        }
        else if (CanSwitch)
            await KeyPageEffects.Grant(Player, ModelDb.Card<KeyStanceCard>());
        var scheduled = _pending.ToArray();
        _pending.Clear();
        foreach (var (effect, amount) in scheduled)
            await KeyPageEffects.Apply(this, ctx, effect, amount, Owner, default);
        await Dispatch(ctx, KeyTrigger.Turn);
    }

    public override async Task BeforeSideTurnEnd(PlayerChoiceContext ctx, CombatSide side, IEnumerable<Creature> participants)
    {
        if (!participants.Contains(Owner) || Owner.IsDead) return;
        await Dispatch(ctx, KeyTrigger.End);
        for (int i = 0; i < _ammoAtEnd; i++) await KeyPageEffects.GrantAmmo(this);
        _ammoAtEnd = 0;
    }

    public override Task BeforeCardPlayed(CardPlay play)
    {
        if (play.Player.Creature != Owner) return Task.CompletedTask;
        _played++;
        _current = play.Card;
        _newCard = _playedNames.Add(play.Card.Id);
        _attackSegments = _defenseSegments = 0;
        if (play.Card.Type == CardType.Attack)
        {
            _attacks++;
            if (IsRanged(play.Card)) _rangedAttacks++;
        }
        return Task.CompletedTask;
    }

    public override async Task AfterCardPlayed(PlayerChoiceContext ctx, CardPlay play)
    {
        if (play.Player.Creature != Owner) return;
        await Dispatch(ctx, KeyTrigger.Play, new KeySignal(play.Target, play.Card));
        _current = null;
    }

    public override Task AfterCardDiscarded(PlayerChoiceContext ctx, CardModel card)
    {
        if (card.Owner.Creature != Owner) return Task.CompletedTask;
        _discarded = true;
        return Dispatch(ctx, KeyTrigger.Discard, new KeySignal(Card: card));
    }

    public override Task AfterCardExhausted(PlayerChoiceContext ctx, CardModel card, bool causedByEthereal) =>
        card.Owner.Creature == Owner ? Dispatch(ctx, KeyTrigger.Exhaust, new KeySignal(Card: card)) : Task.CompletedTask;

    public override Task AfterBlockGained(Creature creature, decimal amount, ValueProp props, CardModel? cardSource)
    {
        if (creature != Owner || amount <= 0 || cardSource == null || !props.IsCardOrMonsterMove()) return Task.CompletedTask;
        if (cardSource == _current) _defenseSegments++;
        return Dispatch(new ThrowingPlayerChoiceContext(), KeyTrigger.Guarded, new KeySignal(Card: cardSource, Value: (int)amount));
    }

    public override async Task AfterDamageGiven(PlayerChoiceContext ctx, Creature? dealer, DamageResult result,
        ValueProp props, Creature target, CardModel? cardSource)
    {
        var receiver = result.Receiver;
        if (dealer != Owner || receiver.Side == Owner.Side) return;
        if (cardSource != null && props.IsCardOrMonsterMove())
        {
            int held = _bonusNextHit;
            bool first = cardSource == _current && _attackSegments++ == 0;
            if (first && held > 0) _bonusNextHit = 0;
            if (result.UnblockedDamage > 0)
            {
                _lastFoe = receiver;
                await Dispatch(ctx, KeyTrigger.Hit, new KeySignal(receiver, cardSource, result.UnblockedDamage));
            }
            else if (result.BlockedDamage > 0)
                await Dispatch(ctx, KeyTrigger.Miss, new KeySignal(receiver, cardSource, result.BlockedDamage));
        }
        if (result.WasTargetKilled && receiver.IsDead)
            await Dispatch(ctx, KeyTrigger.Kill, new KeySignal(receiver, cardSource));
    }

    public override Task AfterDamageReceived(PlayerChoiceContext ctx, Creature target, DamageResult result,
        ValueProp props, Creature? dealer, CardModel? cardSource)
    {
        var receiver = result.Receiver;
        if (receiver.Side != Owner.Side || result.UnblockedDamage <= 0) return Task.CompletedTask;
        _teamDamage[receiver] = _teamDamage.GetValueOrDefault(receiver) + result.UnblockedDamage;
        if (receiver != Owner) return Task.CompletedTask;
        _wounds += result.UnblockedDamage;
        _hitMe = true;
        _staggered |= Owner.GetPowerAmount<StaggerPower>() * 2 >= Math.Max(1, Owner.CurrentHp);
        if (dealer == null || dealer.Side == Owner.Side || !props.IsCardOrMonsterMove()) return Task.CompletedTask;
        _unblockedMe |= result.BlockedDamage == 0;
        return Dispatch(ctx, KeyTrigger.Hurt, new KeySignal(dealer, cardSource, result.UnblockedDamage));
    }

    public override Task AfterDeath(PlayerChoiceContext ctx, Creature creature, CardModel? source, bool wasRemovalPrevented, float deathAnimLength)
    {
        if (creature == Owner || creature.Side != Owner.Side || !creature.IsDead || wasRemovalPrevented) return Task.CompletedTask;
        _lostAllies++;
        return Dispatch(ctx, KeyTrigger.AllyDeath);
    }

    public override async Task AfterPowerAmountChanged(PlayerChoiceContext ctx, PowerModel power, decimal amount,
        Creature? applier, CardModel? source)
    {
        if (power is PageInterruptedPower && amount > 0 && _sparks.Remove(power.Owner))
        {
            int burn = Math.Min(3, power.Owner.GetPowerAmount<BurnPower>());
            foreach (var foe in Enemies.Where(enemy => enemy != power.Owner).ToArray())
                await KeyPageEffects.Apply(this, ctx, KeyEffect.Burn, burn, foe, default);
        }
        if (power.Owner != Owner || Owner.IsDead) return;
        if (power is ChargePower && amount != 0)
        {
            if (amount > 0) _charged = true;
            else if (source != null)
            {
                _spent = true;
                await Dispatch(ctx, KeyTrigger.ChargeSpend);
            }
        }
        else if (power is PageEmotionPower && amount > 0)
        {
            int levels = PageRuntime.LevelAt(power.Amount) -
                PageRuntime.LevelAt(Math.Max(0, power.Amount - (int)amount));
            for (int i = 0; i < levels; i++) await Dispatch(ctx, KeyTrigger.Emotion);
        }
        else if (power is StaggerPower)
        {
            if (amount < 0 && power.Amount <= 0) _staggerClears++;
            if (amount > 0)
            {
                _staggered |= power.Amount * 2 >= Math.Max(1, Owner.CurrentHp);
                if (power.Amount >= Owner.CurrentHp) await Dispatch(ctx, KeyTrigger.StaggerClear, new KeySignal(Power: power));
            }
        }
        if (source != null && amount > 0 && power is DirectiveStrengthPower or DirectiveDexterityPower or GuardPower or KeyPoisePower)
            await Dispatch(ctx, KeyTrigger.BuffGiven, new KeySignal(Power: power));
    }

    public override decimal ModifyDamageAdditive(Creature? target, decimal amount, ValueProp props,
        Creature? dealer, CardModel? cardSource, CardPlay? play)
    {
        if (dealer != Owner || target == Owner || cardSource == null || !props.IsPoweredAttack()) return 0;
        var signal = new KeySignal(target, cardSource);
        var die = Die(cardSource);
        int bonus = Bonuses(KeyTrigger.Damage, signal).Sum(use =>
            use.Rule.Effect == KeyEffect.Dash ? Math.Clamp((PageCombat.Speed(Owner) - EnemySpeed(target)) / 2, 0, use.Rule.Amount) :
            use.Rule.Effect == KeyEffect.Breath ? Math.Min(use.Rule.Amount, Owner.GetPowerAmount<BleedPower>() / 3) : use.Rule.Amount);
        if (die != null && (die == _directiveDie || _stance is >= 0 and < 3 && die == StanceAttack(_stance)))
        {
            if (die == _directiveDie) bonus++;
            if (_stance is >= 0 and < 3 && die == StanceAttack(_stance)) bonus++;
        }
        if (Page?.Range != "Near" && IsRanged(cardSource) && IsFirstRanged(cardSource)) bonus++;
        if (IsFirstDie(cardSource, defense: false)) bonus += _bonusNextHit;
        return bonus;
    }

    public override decimal ModifyDamageMultiplicative(Creature? target, decimal amount, ValueProp props,
        Creature? dealer, CardModel? cardSource, CardPlay? play) => dealer == Owner && target != Owner && props.IsPoweredAttack()
            ? 1m + Math.Min(25, Owner.GetPowerAmount<SmokePower>() * SmokeRate) / 100m : 1m;

    public override decimal ModifyBlockAdditive(Creature target, decimal amount, ValueProp props, CardModel? cardSource, CardPlay? play)
    {
        if (target != Owner || cardSource == null || !props.IsCardOrMonsterMove()) return 0;
        return Bonuses(KeyTrigger.Block, new KeySignal(Card: cardSource)).Sum(use => use.Rule.Amount) + (_stance == 3 ? 1 : 0);
    }

    public override decimal ModifyHpLostBeforeOsty(Creature target, decimal amount, ValueProp props, Creature? dealer,
        CardModel? cardSource, DamagePreviewTiming timing)
    {
        if (target != Owner || dealer == null || dealer.Side == Owner.Side || amount <= 0 || !props.IsCardOrMonsterMove()) return amount;
        if (!_coreProtectionUsed && Page is { Protection: > 0 } page)
        {
            if (timing == DamagePreviewTiming.None) _coreProtectionUsed = true;
            amount = Math.Max(0, amount - page.Protection);
        }
        foreach (var use in Bonuses(KeyTrigger.Reduce, new KeySignal(dealer, cardSource)))
        {
            if (amount <= 0) break;
            if (!use.CanUse(dealer)) continue;
            if (timing == DamagePreviewTiming.None) use.Commit(dealer);
            amount = Math.Max(0, amount - use.Rule.Amount);
        }
        return amount;
    }

    public override decimal ModifyPowerAmountGivenAdditive(PowerModel power, Creature giver, decimal amount, Creature? target, CardModel? source)
    {
        if (giver != Owner || amount <= 0 || source == null) return 0;
        KeyTrigger? trigger = power switch
        {
            BleedPower when target != Owner => KeyTrigger.GiveBleed,
            BurnPower when target != Owner => KeyTrigger.GiveBurn,
            SmokePower when target == Owner => KeyTrigger.GiveSmoke,
            _ => null,
        };
        return trigger is { } kind ? Bonuses(kind, new KeySignal(target, source)).Sum(use => use.Rule.Amount) : 0;
    }

    public override bool ShouldDie(Creature creature)
    {
        if (creature != Owner) return true;
        _revive = At(KeyTrigger.Revive).Where(use => WithinBattle(use) && Matches(use.Rule.When, default))
            .FirstOrDefault(use => use.Rule.Effect != KeyEffect.SafetyNet || Relic?.LastStandUsed == false);
        return _revive == null;
    }

    public override async Task AfterPreventingDeath(Creature creature)
    {
        if (creature != Owner || _revive is not { } use) return;
        _revive = null;
        use.Commit(null);
        await KeyPageEffects.Revive(this, use.Rule.Effect, use.Rule.Amount);
    }

    private IEnumerable<UseState> Bonuses(KeyTrigger trigger, KeySignal signal) => At(trigger)
        .Where(use => Matches(use.Rule.When, signal, trigger == KeyTrigger.Block));

    private int BattleUses(UseState use) => use.Passive.Id == 241102
        ? At(KeyTrigger.Kill).Concat(At(KeyTrigger.AllyDeath)).Where(item => item.Passive.Id == 241102).Sum(item => item.BattleUses)
        : use.BattleUses;
    private bool WithinBattle(UseState use) => use.Rule.Battle == 0 || BattleUses(use) < use.Rule.Battle;

    private async Task Dispatch(PlayerChoiceContext ctx, KeyTrigger trigger, KeySignal signal = default)
    {
        if (Owner.IsDead) return;
        foreach (var use in At(trigger))
        {
            var rule = use.Rule;
            if (!WithinBattle(use) || !Matches(rule.When, signal)) continue;
            if (++use.Seen % rule.Every != 0 || !use.CanUse(signal.Target)) continue;
            if (rule.Chance < 100 && Player.RunState.Rng.CombatCardGeneration.NextInt(100) >= rule.Chance) continue;
            var recipients = Recipients(rule.Target, signal).Where(target => target.IsAlive).ToArray();
            if (recipients.Length == 0) continue;
            use.Commit(signal.Target);
            foreach (var target in recipients)
                await KeyPageEffects.Apply(this, ctx, rule.Effect, rule.Amount, target, signal);
        }
    }

    private IEnumerable<Creature> Recipients(KeyTarget target, KeySignal signal) => target switch
    {
        KeyTarget.Foe => signal.Target is { } foe ? [foe] : [],
        KeyTarget.RandomFoe => Pick(Enemies, 1), KeyTarget.Enemies => Enemies,
        KeyTarget.TwoFoes => Pick(Enemies, 2), KeyTarget.TwoAllies => Pick(Team, 2), KeyTarget.Team => Team,
        KeyTarget.WeakestAlly => [Team.MinBy(unit => (double)unit.CurrentHp / unit.MaxHp) ?? Owner],
        KeyTarget.MostHurtAlly => _pastHurtAlly is { IsAlive: true } ally ? [ally] : [],
        _ => [Owner],
    };

    internal IEnumerable<T> Pick<T>(IEnumerable<T> candidates, int count)
    {
        var pool = candidates.ToList();
        while (pool.Count > 0 && count-- > 0)
        {
            int index = Player.RunState.Rng.CombatCardGeneration.NextInt(pool.Count);
            T result = pool[index];
            pool.RemoveAt(index);
            yield return result;
        }
    }

    private bool Matches(KeyWhen when, KeySignal signal, bool defense = false)
    {
        var card = signal.Card;
        var page = card as LorPage;
        var foe = signal.Target;
        bool current = _current != null && _current == card;
        var die = Die(card);
        return when switch
        {
            KeyWhen.Any => true,
            KeyWhen.Slash => die == PageDieKind.Slash, KeyWhen.Pierce => die == PageDieKind.Pierce,
            KeyWhen.Blunt => die == PageDieKind.Blunt, KeyWhen.Evade => die == PageDieKind.Evade,
            KeyWhen.FirstTurn => _round <= 1, KeyWhen.EarlyTurns => _round <= 2, KeyWhen.LaterTurn => _round >= 3,
            KeyWhen.FourthTurn => _round >= 4, KeyWhen.Ranged => IsRanged(card) || card == null &&
                foe?.Monster?.NextMove?.Intents.OfType<AttackIntent>().Any(intent => intent.Repeats > 1) == true,
            KeyWhen.RangedFirst => _round <= 1 && IsRanged(card),
            KeyWhen.RangedFirstDie => IsRanged(card) && IsFirstRanged(card) && IsFirstDie(card, false),
            KeyWhen.Melee => card is { Type: CardType.Attack } && !IsRanged(card),
            KeyWhen.FirstAttack => (current ? _attacks : _attacks + 1) == 1,
            KeyWhen.ThirdCard => (current ? _played : _played + 1) % 3 == 0,
            KeyWhen.ThirdAttackEarly => _round <= 3 && (current ? _attacks : _attacks + 1) == 3 && IsFirstDie(card, false),
            KeyWhen.NewCard => current && _newCard, KeyWhen.DifferentThreeDice => page?.DistinctActiveDice >= 3,
            KeyWhen.FirstDie => IsFirstDie(card, defense), KeyWhen.SingleDie => page?.ActiveAttackDice == 1,
            KeyWhen.HighCost => card is { EnergyCost.CostsX: false } && card.EnergyCost.Canonical >= 3,
            KeyWhen.FoeBleed => foe?.GetPowerAmount<BleedPower>() > 0,
            KeyWhen.FoeBurn => foe?.GetPowerAmount<BurnPower>() > 0,
            KeyWhen.FoeSmoke => foe?.GetPowerAmount<SmokePower>() >= 5,
            KeyWhen.FoeParalyzed => foe?.GetPowerAmount<PageParalysisPower>() > 0,
            KeyWhen.FoeVulnerable => foe?.GetPowerAmount<IndexFragilePower>() >= 3,
            KeyWhen.FoeDefends => foe?.Monster?.NextMove?.Intents.Any(intent => intent is DefendIntent) == true,
            KeyWhen.BlockedFirst => foe?.Block > 0 && IsFirstDie(card, false),
            KeyWhen.Faster => foe != null && PageCombat.Speed(Owner) > EnemySpeed(foe),
            KeyWhen.FasterThree => card is { Type: CardType.Attack } && !IsRanged(card) && foe != null && PageCombat.Speed(Owner) >= EnemySpeed(foe) + 3,
            KeyWhen.SpeedFour => PageCombat.Speed(Owner) >= 4, KeyWhen.SpeedFive => PageCombat.Speed(Owner) >= 5,
            KeyWhen.LowFoe => foe != null && foe.CurrentHp * 100L <= foe.MaxHp * 15L,
            KeyWhen.LowHp => Owner.CurrentHp * 100L <= Owner.MaxHp * 30L,
            KeyWhen.EmotionOne => PageCombat.EmotionLevel(Owner) >= 1, KeyWhen.EmotionTwo => PageCombat.EmotionLevel(Owner) >= 2,
            KeyWhen.EmotionThree => PageCombat.EmotionLevel(Owner) >= 3, KeyWhen.EmotionFour => PageCombat.EmotionLevel(Owner) >= 4,
            KeyWhen.EmotionFive => PageCombat.EmotionLevel(Owner) >= 5,
            KeyWhen.EmptyHand => Player.PlayerCombatState?.Hand.Cards.Count == 0,
            KeyWhen.FewCards => Player.PlayerCombatState?.Hand.Cards.Count <= 2,
            KeyWhen.EmptyEnergy => Player.PlayerCombatState?.Energy == 0,
            KeyWhen.NoPlay => _played == 0, KeyWhen.Solo => Team.Count() <= 1,
            KeyWhen.TeamAlive => _startingTeam > 1 && _lostAllies == 0, KeyWhen.TeamDead => _startingTeam > 1 && Team.Count() == 1,
            KeyWhen.TookDamage => _hitMe, KeyWhen.NoBlock => _unblockedMe, KeyWhen.PreviousHurt => _hitMeLast,
            KeyWhen.DiscardedLast => _discardedLast, KeyWhen.DidDiscard => _discarded,
            KeyWhen.ChargeLast => _chargedLast && PageCombat.EmotionLevel(Owner) >= 2,
            KeyWhen.SpentLast => _spentLast && PageCombat.EmotionLevel(Owner) >= 2,
            KeyWhen.ChargeAny => Owner.GetPowerAmount<ChargePower>() > 0, KeyWhen.ChargeSix => Owner.GetPowerAmount<ChargePower>() >= 6,
            KeyWhen.ChargeTen => Owner.GetPowerAmount<ChargePower>() >= 10,
            KeyWhen.SmokeSelf => Owner.GetPowerAmount<SmokePower>() > 0, KeyWhen.SmokeEight => Owner.GetPowerAmount<SmokePower>() >= 6,
            KeyWhen.SmokeTen => Owner.GetPowerAmount<SmokePower>() >= 8, KeyWhen.BleedingSelf => Owner.GetPowerAmount<BleedPower>() >= 3,
            KeyWhen.BurningSelf => Owner.GetPowerAmount<BurnPower>() > 0,
            KeyWhen.RecoveredStagger => _staggerClears > 0, KeyWhen.AllyLost => _lostAllies > 0, KeyWhen.AfterStun => _staggeredLast,
            KeyWhen.Resonating => !IsRanged(card) && foe?.GetPowerAmount<TremorPower>() is int tremor && tremor >= 2 && Math.Abs(PageCombat.Speed(Owner) - tremor) <= 1,
            KeyWhen.SmokeCard => page?.HasTag("烟气") == true,
            KeyWhen.LastTarget => _lastFoe?.IsAlive == true,
            KeyWhen.Weakness => foe != null && (foe.HasPower<VulnerablePower>() || foe.HasPower<IndexFragilePower>() || foe.HasPower<PageBrittlePower>()),
            KeyWhen.AmmoCard => page?.IsAmmo == true, KeyWhen.RangedExhaust => IsRanged(card) && card!.Keywords.Contains(CardKeyword.Exhaust),
            KeyWhen.Breakdown => (Owner.GetPower<LibraryBookPower>()?.PolarityDifference ?? 0) > 0,
            KeyWhen.BreakdownThree => (Owner.GetPower<LibraryBookPower>()?.PolarityDifference ?? 0) >= 3,
            KeyWhen.BurningMelee => !IsRanged(card) && foe?.HasPower<BurnPower>() == true,
            KeyWhen.BleedingMelee => !IsRanged(card) && foe?.HasPower<BleedPower>() == true,
            KeyWhen.Unsealed => Owner.HasPower<BladeLiberationPower>(),
            KeyWhen.MarkedBurnCard => card != null && _burnMarked.Contains(card),
            _ => false,
        };
    }

    private bool IsFirstDie(CardModel? card, bool defense) => card != _current || (defense ? _defenseSegments : _attackSegments) == 0;
    private bool IsFirstRanged(CardModel? card) => card == _current ? _rangedAttacks == 1 : _rangedAttacks == 0;
    private static bool IsRanged(CardModel? card) => card is LorPage { IsRanged: true };
    private static PageDieKind? Die(CardModel? card) => card is LorPage page
        ? page.ResolvingDie ?? page.FirstActiveDie : card != null && KurokumoSlash.IsSlash(card) ? PageDieKind.Slash : null;

    private static int EnemySpeed(Creature? creature)
    {
        if (creature == null) return 3;
        var attacks = creature.Monster?.NextMove?.Intents.OfType<AttackIntent>().ToArray() ?? [];
        return PageCombat.Speed(creature) + (attacks.Any(attack => attack.Repeats > 1) ? 2 : attacks.Length > 0 ? 1 : 0);
    }

    internal void Queue(KeyEffect effect, int amount) => _pending.Add((effect, amount));
    internal void AddDash(int amount) => _bonusNextHit += amount;
    internal void QueueAmmo(int amount) => _ammoAtEnd += amount;
    internal void Spark(Creature creature) => _sparks[creature] = _round + 1;
    internal void MarkBurn(IEnumerable<CardModel> cards) => _burnMarked.UnionWith(cards);
    internal void AddHealing(int amount) { if ((_healedByBlood += amount) == 2) Queue(KeyEffect.Strength, 1); }
    internal int WoundedTiers => _wounds / Math.Max(1, Owner.MaxHp * 3 / 10);
    internal int LostAllies => _lostAllies;
    internal int StaggerClears => _staggerClears;
    internal void SetDirectiveDie(int kind) => _directiveDie = (PageDieKind)kind;
    internal void StartStance(int stance) => _stance = stance;
    internal void SpendDirective() => _usedDirective = true;

    internal void SwitchStance()
    {
        if (!CanSwitch) return;
        _stance = (_stance + 1) % 4;
        _lastStanceRound = _round;
    }

    internal async Task SetMark(PlayerChoiceContext ctx, int amount)
    {
        if (_lastFoe is not { IsAlive: true } foe) return;
        if (_marked?.GetPower<KeyDesignationPower>() is { } old && _marked != foe)
            await PowerCmd.ModifyAmount(ctx, old, -amount, Owner, null, silent: true);
        _marked = foe;
        if (!foe.HasPower<KeyDesignationPower>())
            await PowerCmd.Apply<KeyDesignationPower>(ctx, foe, amount, Owner, null);
    }

    internal static string StanceName(int stance) => stance == 3 ? "防御" : PageRuleText.DieName(StanceAttack(stance));
    private static PageDieKind StanceAttack(int stance) => stance switch { 0 => PageDieKind.Slash, 1 => PageDieKind.Pierce, _ => PageDieKind.Blunt };
}
