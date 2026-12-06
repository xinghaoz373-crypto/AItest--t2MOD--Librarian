using BaseLib.Abstracts;
using BaseLib.Utils;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.CardPools;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using MegaCrit.Sts2.Core.ValueProps;
using T2Mod.Powers;

namespace T2Mod.Cards;

/// <summary>阵营标签用于奖励，实战效果始终来自书页和每颗骰子的结算规则。</summary>
public abstract class LorPage : ConstructedCardModel
{
    private readonly int _sourceId;
    private readonly string _title;
    private readonly string _art;
    private readonly string _description;
    private readonly PageSetting _settings;
    private readonly PageDie[] _dice;
    private readonly PageRule[] _rules;
    private readonly string[] _dieVars;
    private readonly int _trigram;

    private int _playCount;
    private int _hitsTaken;

    protected LorPage(int sourceId, int cost, CardType type, CardRarity rarity, TargetType target,
        string title, string art, string faction, string[] mechanics,
        PageStyle style, PageSetting settings, PageDie[] dice, PageRule[] rules)
        : base(cost, type, rarity, target, true, false)
    {
        _sourceId = sourceId;
        _title = title;
        _art = art;
        _settings = settings;
        _dice = dice;
        _rules = rules;
        _trigram = rules.FirstOrDefault(r => r.Action == PageAction.Trigram).Amount;
        _dieVars = new string[dice.Length];
        SourceFaction = faction;
        Mechanics = mechanics;
        Style = style;

        bool haveAttack = false;
        bool haveBlock = false;
        for (int i = 0; i < dice.Length; i++)
        {
            var die = dice[i];
            string name = $"Die{i + 1}";
            if (die.IsAttack && !haveAttack)
            {
                name = DamageVar.defaultName;
                haveAttack = true;
            }
            else if (!die.IsAttack && !haveBlock)
            {
                name = BlockVar.defaultName;
                haveBlock = true;
            }
            _dieVars[i] = name;
            if (die.IsAttack)
                WithVar(new DamageVar(name, die.Amount, Has(PageSetting.Unmodified) ? ValueProp.Unpowered : ValueProp.Move));
            else
                WithVar(new BlockVar(name, die.Amount, ValueProp.Move));
        }
        if (_sourceId is 406007 or 406008)
            WithVar("StarterEffect", 2, 1);
        if (_sourceId == 607008)
            WithVar("Manifestation", 4, 2);

        if (Has(PageSetting.Exhaust))
            WithKeyword(CardKeyword.Exhaust);
        if (Has(PageSetting.Ethereal))
            WithKeyword(CardKeyword.Ethereal);
        if (dice.Length == 0 && cost > 0)
            WithCostUpgradeBy(-1);
        else if (dice.Length == 0)
            WithKeyword(CardKeyword.Innate, UpgradeType.Add);

        WithTips(SlashHoverTip.For);
        _description = DescribePage();
    }

    public IReadOnlyList<string> Mechanics { get; }
    public string SourceFaction { get; }
    internal int SourceId => _sourceId;
    internal PageStyle Style { get; }
    internal PageDieKind? ResolvingDie { get; private set; }
    internal bool LastOffensiveDie { get; private set; }
    internal int DefenseDice => _dice.Count(die => !die.IsAttack);
    internal int ActiveAttackDice => _dice.Count(die => die.IsAttack && !die.Counter);
    internal int DistinctActiveDice => _dice.Where(die => !die.Counter).Select(die => die.Kind).Distinct().Count();
    internal PageDieKind? FirstActiveDie => _dice.Where(die => !die.Counter).Select(die => (PageDieKind?)die.Kind).FirstOrDefault();
    internal bool CanApplyBurn => _rules.Concat(_dice.SelectMany(die => die.Rules))
        .Any(rule => rule.Action is PageAction.Burn or PageAction.EmotionBurn or PageAction.Quench);
    internal bool HasSlash => _dice.Any(d => d.Kind == PageDieKind.Slash);
    internal bool IsAmmo => Has(PageSetting.Ammo);
    internal bool IsRanged => Style is PageStyle.Ranged or PageStyle.Individual or PageStyle.Summation;
    internal bool UsesMassClash => Style is PageStyle.Individual or PageStyle.Summation;
    internal bool IsUnion => _rules.Any(rule => rule.Action == PageAction.Formation);
    internal bool Has(PageSetting setting) => _settings.HasFlag(setting);
    internal int FirstAttackAmount => Enumerable.Range(0, _dice.Length)
        .Where(i => _dice[i].IsAttack && !_dice[i].Counter).Select(DieAmount).FirstOrDefault();

    public bool HasTag(string tag) => SourceFaction == tag || Mechanics.Contains(tag);
    public override string CustomPortraitPath => _art;
    public override CardPoolModel VisualCardPool => Has(PageSetting.NeutralFrame)
        ? ModelDb.CardPool<ColorlessCardPool>()
        : base.VisualCardPool;

    public override List<(string, string)> Localization => new CardLoc(_title, _description);

    protected override bool IsPlayable
    {
        get
        {
            if (!IsMutable || CombatState == null)
                return true;
            if (Has(PageSetting.BladeStage) && !IndexState.HasBladeLiberation(Owner))
                return false;
            if (Has(PageSetting.ChargeGate) && Owner.Creature.GetPowerAmount<ChargePower>() < 8)
                return false;
            if (Has(PageSetting.EmotionGate) && PageCombat.EmotionLevel(Owner.Creature) < 3)
                return false;
            if (Has(PageSetting.TurnThree) && Owner.PlayerCombatState?.TurnNumber < 3)
                return false;
            return _trigram == 0 || PageTrigramPower.CanPlay(Owner, _trigram);
        }
    }

    protected override void OnUpgrade()
    {
        base.OnUpgrade();
        for (int i = 0; i < _dieVars.Length; i++)
            DynamicVars[_dieVars[i]].UpgradeValueBy(_dice[i].Upgrade);
    }

    public override Task AfterDamageReceived(PlayerChoiceContext choiceContext, Creature target,
        DamageResult result, ValueProp props, Creature? dealer, CardModel? cardSource)
    {
        if (Has(PageSetting.InjuryDiscount) && Pile?.Type == PileType.Hand &&
            target == Owner.Creature && result.UnblockedDamage > 0)
            _hitsTaken++;
        return Task.CompletedTask;
    }

    public override bool TryModifyEnergyCostInCombat(CardModel card, decimal originalCost, out decimal modifiedCost)
    {
        modifiedCost = originalCost;
        if (card != this || CombatState == null)
            return false;

        if (Has(PageSetting.FixedCost))
            modifiedCost = EnergyCost.GetWithModifiers(CostModifiers.None);
        if (Has(PageSetting.EnergyMaxCost))
            modifiedCost = Owner.PlayerCombatState?.MaxEnergy ?? originalCost;
        if (Has(PageSetting.CombatDiscount))
            modifiedCost -= Math.Min(2, _playCount);
        if (Has(PageSetting.InjuryDiscount))
            modifiedCost -= Math.Min(3, _hitsTaken);
        if (Has(PageSetting.EmotionDiscount) && PageCombat.EmotionLevel(Owner.Creature) >= 3)
            modifiedCost--;
        if (Has(PageSetting.CopyDiscount))
            modifiedCost -= Owner.PlayerCombatState!.Hand.Cards.Count(c => c != this && c.Id == Id);
        if (Has(PageSetting.Furioso))
        {
            var (attacks, workshops) = FuriosoProgress(Owner);
            modifiedCost = workshops >= 9
                ? 0
                : modifiedCost - Math.Min(2, attacks / 2);
        }
        modifiedCost = Math.Max(0, modifiedCost);
        return originalCost != modifiedCost;
    }

    public override async Task AfterCardDiscarded(PlayerChoiceContext choiceContext, CardModel card)
    {
        if (card != this || (!Has(PageSetting.Ammo) && !Has(PageSetting.ExhaustOnDiscard) &&
                             !_rules.Any(r => r.Timing == PageTiming.Discard)))
            return;

        var state = new PagePlay(this, choiceContext, null, null);
        await PageCombat.ApplyRules(state, _rules, PageTiming.Discard);
        if ((Has(PageSetting.Ammo) || Has(PageSetting.ExhaustOnDiscard)) && Pile?.Type == PileType.Discard)
            await CardCmd.Exhaust(choiceContext, this);
    }

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        _playCount++;
        if (CombatState == null)
            return;

        var chosen = TargetType == TargetType.AnyEnemy ? LibraryBookPower.OverrideTarget(play) ?? play.Target : play.Target;
        var state = new PagePlay(this, ctx, play, chosen);
        if (Has(PageSetting.ChargeGate))
            await PageCombat.ApplyRules(state, [new(PageTiming.Use, PageAction.SpendCharge, 8)], PageTiming.Use);
        await PageCombat.ApplyRules(state, _rules, PageTiming.Start);
        await PageCombat.ApplyRules(state, _rules, PageTiming.Use);
        if (Style == PageStyle.Summation)
        {
            int activeDice = _dice.Count(die => die.IsAttack && !die.Counter);
            int startingPower = _dice.Select((die, i) => (die, i))
                .Where(item => item.die.IsAttack && !item.die.Counter).Sum(item => DieAmount(item.i));
            foreach (var enemy in state.Enemies.OfType<Creature>())
            {
                int score = startingPower + (state.PageBonus + PageCombat.Speed(state.Self) - 3) * activeDice +
                    KeyPageStatusPower.MassBoost(state.Self, enemy, this);
                state.SetSummation(enemy, score);
                bool won = state.SummationWon(enemy);
                bool interrupted = won && await LibraryPageTools.Stun(ctx, state.Self, enemy, this);
                string outcome = won ? (interrupted ? "拼赢，行动已作废" : "拼赢，行动未中断") : "未超过，攻击不结算";
                PageResolutionPower.AddLine(state, $"清算 · {enemy.Name} · {score} 对 {state.Intent(enemy).Total}" +
                    $"，{outcome}");
            }
        }

        try
        {
            int last = Array.FindLastIndex(_dice, die => die.IsAttack && !die.Counter);
            for (int i = 0; i < _dice.Length && Owner.Creature.IsAlive; i++)
            {
                var die = _dice[i];
                if (state.SkipDice > 0)
                {
                    state.SkipDice--;
                    continue;
                }
                if (die.Counter)
                {
                    await PageCounterPower.Arm(state, die, DieAmount(i));
                    continue;
                }

                state.Foe = state.Focus;
                state.Die = die;
                state.DieBonus = state.NextBonus;
                state.NextBonus = 0;
                if (i == _dice.Length - 1)
                    state.DieBonus += state.LastBonus;
                state.DieBonus += PageCombat.KindBonus(state.Self, die.Kind);

                ResolvingDie = die.Kind;
                LastOffensiveDie = i == last;
                if (die.IsAttack)
                {
                    var targets = TargetType == TargetType.AllEnemies ? state.Enemies : [state.Focus];
                    foreach (var enemy in targets.OfType<Creature>().Where(enemy => enemy.IsAlive && enemy.IsHittable))
                        await ResolveAttack(state, die, DieAmount(i), enemy);
                }
                else
                    await ResolveDefense(state, die, DieAmount(i));
            }
            if (state.CopyFirstDie && state.Focus is { IsAlive: true } copyTarget)
            {
                int index = Array.FindIndex(_dice, die => die.IsAttack && !die.Counter);
                if (index >= 0)
                    await Strike(state, copyTarget, _dice[index].Kind, DieAmount(index));
            }
            state.Foe = state.Focus;
            await PageCombat.ApplyRules(state, _rules, PageTiming.End);
            await PageCombat.GainEmotion(state, state.EarnedExtraEmotion ? 2 : 1);
            if (Has(PageSetting.EgoRecharge)) await LibraryEgoRechargePower.Register(ctx, this);
            await PageResolutionPower.Publish(state);
        }
        finally
        {
            ResolvingDie = null;
            LastOffensiveDie = false;
        }
    }

    private async Task ResolveAttack(PagePlay state, PageDie die, int basis, Creature enemy)
    {
        if (state.Self.IsDead || CombatManager.Instance.IsOverOrEnding)
            return;

        state.Foe = enemy;
        state.Die = die;
        int baseline = state.DieBonus;
        state.PressureBonus = 0;
        state.DamagePercent = 0;
        state.Repeats = 0;
        state.LastDamage = 0;
        state.BankRolls = 0;
        await PageCombat.ApplyRules(state, die.Rules, PageTiming.Roll);
        var bookSignal = new BookSignal(enemy, this, 0, ValueProp.Move, die.Kind, LastOffensiveDie);
        state.DieBonus += LibraryBookPower.Dice(state.Self, BookMoment.Offense, bookSignal);
        int value = Math.Max(0, basis + state.PageBonus + state.DieBonus);
        bool won = true;
        if (Style == PageStyle.Summation)
            won = state.SummationWon(enemy);
        else if (Style == PageStyle.Individual)
        {
            int threat = state.Intent(enemy).Single;
            int score = value + state.PressureBonus + PageCombat.Speed(state.Self) - 3 +
                LibraryBookPower.Dice(state.Self, BookMoment.ClashScore, bookSignal) +
                KeyPageStatusPower.MassBoost(state.Self, enemy, this);
            if (!Has(PageSetting.Unmodified))
                score += state.Self.GetPowerAmount<StrengthPower>();
            won = score > threat;
            PageResolutionPower.AddLine(state, $"交锋 · {enemy.Name} · {score} 对 {threat}" +
                (won ? "，拼赢" : "，未超过，此段无伤害"));
        }
        if (state.BankRolls > 0)
        {
            if (won)
                state.BankedPower += value * state.BankRolls;
            PageResolutionPower.AddLine(state, $"储存 {value * state.BankRolls} 点威力供最后一段使用");
        }
        if (UsesMassClash)
        {
            state.EarnedExtraEmotion |= won;
            await PageCombat.ApplyRules(state, die.Rules, won ? PageTiming.Win : PageTiming.Lose);
        }

        if (state.BankRolls == 0 && won && value > 0 && enemy.IsAlive)
        {
            bool connected = false;
            int damage = Math.Max(1, value * (100 + state.DamagePercent) / 100);
            for (int repeat = 0; repeat <= state.Repeats && enemy.IsAlive && state.Self.IsAlive; repeat++)
            {
                bool wasAlive = enemy.IsAlive;
                int dealt = await Strike(state, enemy, die.Kind, damage);
                state.LastDamage = dealt;
                state.TotalDamage += dealt;
                state.SetPrevious(enemy, dealt > 0);
                connected |= dealt > 0;
                PageResolutionPower.AddLine(state, $"{PageRuleText.DieName(die.Kind)} · {enemy.Name} · " +
                    (dealt > 0 ? $"实际造成 {dealt} 点伤害" : "未造成生命伤害"));
                if (dealt > 0)
                {
                    state.EarnedExtraEmotion = true;
                    await PageCombat.ApplyRules(state, die.Rules, PageTiming.Hit);
                }
                if (wasAlive && enemy.IsDead)
                {
                    await PageCombat.ApplyRules(state, die.Rules, PageTiming.Kill);
                    await PageCombat.ApplyRules(state, _rules, PageTiming.Kill);
                }
            }
            if (!UsesMassClash)
                await PageCombat.ApplyRules(state, die.Rules, connected ? PageTiming.Win : PageTiming.Lose);
        }
        else
            state.SetPrevious(enemy, false);

        state.DieBonus = baseline;
    }

    private static async Task ResolveDefense(PagePlay state, PageDie die, int basis)
    {
        await PageCombat.ApplyRules(state, die.Rules, PageTiming.Roll);
        var signal = new BookSignal(state.Foe, state.Card, 0, ValueProp.Move, die.Kind);
        int value = Math.Max(0, basis + state.PageBonus + state.DieBonus +
            LibraryBookPower.Dice(state.Self, BookMoment.Defense, signal));
        int gained = (int)await CreatureCmd.GainBlock(state.Self, value, ValueProp.Move, state.Play, fast: true);
        PageResolutionPower.AddLine(state, $"{PageRuleText.DieName(die.Kind)} · 获得 {gained} 点格挡");
        if (gained > 0)
        {
            state.EarnedExtraEmotion = true;
            state.WonDefense = true;
            PageContractPower.RecordDefense(state.Self);
            if (die.Kind == PageDieKind.Evade)
                await PowerCmd.Apply<PageEvasionPower>(state.Choice, state.Self, Math.Max(1, gained / 2),
                                                        state.Self, state.Card);
            await LibraryBookPower.Defended(state, gained);
            await PageCombat.ApplyRules(state, die.Rules, PageTiming.Win);
            await PageCombat.ApplyRules(state, die.Rules, PageTiming.Defend);
        }
        else
            await PageCombat.ApplyRules(state, die.Rules, PageTiming.Lose);
    }

    internal async Task<int> Strike(PagePlay state, Creature target, PageDieKind kind, int amount)
    {
        if (amount <= 0 || !target.IsAlive || !state.Self.IsAlive || CombatManager.Instance.IsOverOrEnding)
            return 0;

        var previous = ResolvingDie;
        ResolvingDie = kind;
        try
        {
            var attack = DamageCmd.Attack(amount).FromCard(this, state.Play).Targeting(target);
            if (state.AttackAnimated)
                attack.WithNoAttackerAnim();
            state.AttackAnimated = true;
            if (Has(PageSetting.Unmodified))
                attack.Unpowered();
            var outcome = await attack.Execute(state.Choice);
            int actual = outcome.Results.SelectMany(r => r).Where(r => r.Receiver == target).Sum(r => r.UnblockedDamage);
            if (actual > 0 && target.IsAlive)
                await PageCombat.OnDiceHit(state, target, kind);
            return actual;
        }
        finally
        {
            ResolvingDie = previous;
        }
    }

    internal static (int Attacks, int Workshops) FuriosoProgress(Player player)
    {
        var attacks = CombatManager.Instance.History.CardPlaysFinished
            .Select(entry => entry.CardPlay.Card)
            .Where(c => c.Owner == player && c.Type == CardType.Attack && c is not LorPage { SourceId: 702010 })
            .DistinctBy(c => c.Id).ToArray();
        return (attacks.Length, attacks.Count(c => c is LorPage { SourceId: >= 702001 and <= 702009 }));
    }

    private int DieAmount(int index) => DynamicVars[_dieVars[index]].IntValue;

    internal string? VariableFor(PageRule rule)
    {
        if ((_sourceId == 406007 && rule.Action == PageAction.Draw) ||
            (_sourceId == 406008 && rule.Action == PageAction.Bleed))
            return "StarterEffect";
        return _sourceId == 607008 && rule.Action == PageAction.RedMist ? "Manifestation" : null;
    }

    private string DescribePage()
    {
        var lines = new List<string>();
        if (Style == PageStyle.Summation) lines.Add("清算逐敌比较。把各攻击段的面板值相加，再给每段加上整页威力修正和「速度减 3」。总威力高于敌人意图总伤才结算伤害并作废行动。防御意图的门槛至少为 9，其余至少为 4。");
        if (Style == PageStyle.Individual) lines.Add("交锋逐敌、逐段比较。该段面板威力加上其修正、力量和「速度减 3」，高于敌人最高单段意图伤害才结算。防御意图的门槛至少为 6，其余至少为 3。");
        if (Style == PageStyle.Ranged) lines.Add("远程攻击命中可消耗已装填的子弹。");
        if (Has(PageSetting.CounterOnly)) lines.Add("此页的骰子只用于反击。");
        if (Has(PageSetting.Ammo)) lines.Add("子弹被弃置时也会消耗。");
        if (Has(PageSetting.ChargeGate)) lines.Add("需要并消耗 8 充能。");
        if (Has(PageSetting.EmotionGate)) lines.Add("需要情感达到 3 级。");
        if (Has(PageSetting.TurnThree)) lines.Add("第 3 回合起可用。");
        if (Has(PageSetting.BladeStage)) lines.Add("需要剑刃解放。");
        if (Has(PageSetting.Furioso)) lines.Add("本场每打出 2 种不同的其他攻击牌，本牌减 1 费，最多减 2。打齐 9 种工坊武器后变为 0 费。");
        if (Has(PageSetting.EnergyMaxCost)) lines.Add("费用等于能量上限。");
        if (Has(PageSetting.FixedCost)) lines.Add("费用固定。");
        if (Has(PageSetting.EmotionDiscount)) lines.Add("情感达到 3 级时减 1 费。");
        if (Has(PageSetting.CombatDiscount)) lines.Add("每次用后减 1 费，最多减 2。");
        if (Has(PageSetting.InjuryDiscount)) lines.Add("在手中时，每次受伤减 1 费，最多减 3。");
        if (Has(PageSetting.CopyDiscount)) lines.Add("手中每有一张其他同名牌减 1 费。");
        if (Has(PageSetting.Unmodified)) lines.Add("进攻骰无视威力增减。");
        if (Has(PageSetting.EgoRecharge))
            lines.Add($"消耗后收集 {LibraryEgoRechargePower.NeededCoins} 枚新的情感硬币，这张牌回到弃牌堆。");
        if (_trigram != 0) lines.Add("每回合限一种卦象，轮遍其他三种后才能再次使用同一卦象。");

        foreach (var rule in _rules)
            lines.Add(RuleText(rule) + "。");
        for (int i = 0; i < _dice.Length; i++)
        {
            var die = _dice[i];
            string face = (die.Counter ? "反击" : "") + PageRuleText.DieName(die.Kind) + " {" + _dieVars[i] + "}";
            if (die.Kind == PageDieKind.Evade && !die.Counter)
                face += "，额外获得此次实际格挡一半的闪避";
            if (die.Rules.Length > 0)
                face += "，" + string.Join("，", die.Rules.Select(rule => RuleText(rule, die)));
            lines.Add(face + "。");
        }
        return "#" + string.Join("\n", lines);

        string RuleText(PageRule rule, PageDie? die = null) => PageRuleText.Describe(rule,
            VariableFor(rule) is { } name ? "{" + name + "}" : null,
            style: ContextFor(die));
    }

    internal PageResultContext ContextFor(PageDie? die)
        => die is { IsAttack: false } ? (die.Value.Counter ? PageResultContext.CounterDefense : PageResultContext.Defense)
            : die is { Counter: true } ? PageResultContext.Attack
            : UsesMassClash ? PageResultContext.Mass : PageResultContext.Attack;

    internal static void CancelMove(Creature foe)
    {
        if (!foe.IsAlive || foe.Monster?.MoveStateMachine is not { } machine ||
            foe.Monster.NextMove?.Intents.Any(intent => intent is StunIntent) == true)
            return;

        var previous = machine.StateLog.LastOrDefault()?.Id;
        if (previous == null)
            return;
        var state = new MoveState("STUNNED_BY_CLASH", _ => Task.CompletedTask, new StunIntent())
        {
            FollowUpStateId = previous,
            MustPerformOnceBeforeTransitioning = true,
        };
        foe.Monster.SetMoveImmediate(state, forceTransition: true);
    }
}
