using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.ValueProps;
using T2Mod.Powers;

namespace T2Mod.Cards;

internal readonly record struct PageIntent(int Single, int Total, bool Defends, int Speed);

/// <summary>只存在于一次出牌中。每个敌人的意图和上颗骰子的命中结果独立记录。</summary>
internal sealed class PagePlay
{
    private readonly Dictionary<Creature, PageIntent> _intents = new();
    private readonly HashSet<Creature> _previousHits = new();
    private readonly HashSet<Creature> _summationWins = new();
    private readonly HashSet<PageAction> _spentActions = new();

    internal PagePlay(LorPage card, PlayerChoiceContext choice, CardPlay? play, Creature? focus)
    {
        Card = card;
        Choice = choice;
        Play = play;
        Enemies = card.Owner.Creature.CombatState?.HittableEnemies.Cast<Creature?>().ToArray() ?? [];
        Focus = focus ?? (card.UsesMassClash
            ? Enemies.OfType<Creature>().OrderByDescending(enemy => Intent(enemy).Total).FirstOrDefault()
            : Enemies.OfType<Creature>().FirstOrDefault());
        Foe = Focus;
    }

    internal LorPage Card { get; }
    internal PlayerChoiceContext Choice { get; }
    internal CardPlay? Play { get; }
    internal Player Player => Card.Owner;
    internal Creature Self => Player.Creature;
    internal Creature?[] Enemies { get; }
    internal Creature? Focus { get; }
    internal IEnumerable<CardModel> Hand => Player.PlayerCombatState?.Hand.Cards.Where(card => card != Card) ?? [];
    internal Creature? Foe { get; set; }
    internal PageDie Die { get; set; }
    internal bool AttackAnimated { get; set; }
    internal bool Resonated { get; set; }
    internal bool EarnedExtraEmotion { get; set; }
    internal bool WonDefense { get; set; }
    internal bool CopyFirstDie { get; set; }
    internal int DiscardCount { get; set; }
    internal int Spent { get; set; }
    internal int PageBonus { get; set; }
    internal int DieBonus { get; set; }
    internal int NextBonus { get; set; }
    internal int LastBonus { get; set; }
    internal int DamagePercent { get; set; }
    internal int PressureBonus { get; set; }
    internal int Repeats { get; set; }
    internal int SkipDice { get; set; }
    internal int LastDamage { get; set; }
    internal int TotalDamage { get; set; }
    internal int BankRolls { get; set; }
    internal int BankedPower { get; set; }
    internal List<string> Resolution { get; } = [];
    internal bool First(PageAction action) => _spentActions.Add(action);

    internal PageIntent Intent(Creature? enemy)
    {
        if (enemy == null)
            return default;
        if (_intents.TryGetValue(enemy, out var known))
            return known;

        var result = PageCombat.ReadIntent(Self, enemy);
        _intents[enemy] = result;
        return result;
    }

    internal void SetSummation(Creature? enemy, int score)
    {
        if (enemy != null && score > Intent(enemy).Total)
            _summationWins.Add(enemy);
    }

    internal bool SummationWon(Creature? enemy) => enemy != null && _summationWins.Contains(enemy);

    internal void SetPrevious(Creature enemy, bool hit)
    {
        if (hit) _previousHits.Add(enemy);
        else _previousHits.Remove(enemy);
    }

    internal bool Previous(Creature? enemy) => enemy != null && _previousHits.Contains(enemy);
}

internal static class PageCombat
{
    internal const int MaxBleedDamageStacks = 9;
    internal static PageIntent ReadIntent(Creature observer, Creature enemy)
    {
        var intents = enemy.Monster?.NextMove?.Intents;
        var attacks = intents?.OfType<AttackIntent>().ToArray() ?? [];
        int single = attacks.Select(attack => attack.GetSingleDamage([observer], enemy)).DefaultIfEmpty(0).Max();
        int total = attacks.Sum(attack => attack.GetTotalDamage([observer], enemy));
        bool defends = intents?.Any(intent => intent is DefendIntent) == true;
        return new PageIntent(Math.Max(defends ? 6 : 3, single),
                                    Math.Max(defends ? 9 : 4, total), defends,
                                    total > single ? 5 : single > 0 ? 4 : 3);
    }

    internal static int EmotionLevel(Creature creature) =>
        PageRuntime.LevelAt(creature.GetPowerAmount<PageEmotionPower>());

    internal static bool IsStaggered(Creature creature)
        => LibraryPageTools.IsStunned(creature) ||
           creature.GetPowerAmount<StaggerPower>() * 2L >= Math.Max(1, creature.CurrentHp);

    internal static int Speed(Creature creature) =>
        3 + creature.GetPowerAmount<PageTempoPower>() - creature.GetPowerAmount<IndexBindPower>() +
        PageRuntime.BonusSpeed(creature);

    internal static int KindBonus(Creature creature, PageDieKind kind) => kind switch
    {
        PageDieKind.Slash => creature.GetPowerAmount<PageSlashPower>(),
        PageDieKind.Pierce => creature.GetPowerAmount<PagePiercePower>(),
        _ => 0,
    };

    internal static Task GainEmotion(PagePlay state, int amount) =>
        GainEmotion(state.Choice, state.Card, amount);

    internal static async Task GainEmotion(PlayerChoiceContext choice, CardModel card, int amount = 1)
    {
        var owner = card.Owner.Creature;
        // 装有情感等级时以实际攻防结果为准，不叠加司书本体原有的出牌奖励。
        if (owner.Powers.OfType<IEmotionLevel>().Any()) return;
        int added = Math.Min(amount, 20 - owner.GetPowerAmount<PageEmotionPower>());
        if (added > 0 && owner.IsAlive && !CombatManager.Instance.IsOverOrEnding)
            await PowerCmd.Apply<PageEmotionPower>(choice, owner, added, owner, card, silent: true);
        if (amount > 0 && owner.IsAlive && !CombatManager.Instance.IsOverOrEnding)
            await LibraryEgoRechargePower.Earn(choice, card, amount);
    }

    internal static async Task OnDiceHit(PagePlay state, Creature target, PageDieKind kind)
    {
        if (kind == PageDieKind.Slash && state.Self.GetPowerAmount<PageSlashBleedPower>() is > 0 and var bleed)
            await PagePendingPower.Queue(state, target, PageAction.Bleed, bleed, 1, 1);
        if (kind == PageDieKind.Blunt && state.Self.GetPowerAmount<PageBluntStaggerPower>() is > 0 and var stagger)
            await Apply<StaggerPower>(state, target, stagger);
        if (state.Card.IsRanged)
            await FireAmmo(state, target);
    }

    internal static async Task ApplyRules(PagePlay state, IEnumerable<PageRule> rules, PageTiming timing)
    {
        foreach (var rule in rules)
        {
            if (rule.Timing != timing || !Matches(state, rule))
                continue;

            int amount = state.Card.VariableFor(rule) is { } name
                ? state.Card.DynamicVars[name].IntValue
                : rule.Amount;
            if (IsContextAction(rule.Action))
            {
                await ApplyContext(state, rule.Action, amount);
                if (timing != PageTiming.Roll)
                    PageResolutionPower.AddLine(state, PageRuleText.Describe(rule with { Amount = amount },
                        withTiming: false, style: state.Card.ContextFor(state.Die)));
                continue;
            }

            foreach (var recipient in Recipients(state, rule.Recipient).ToArray())
            {
                if (rule.Delay == 0 && recipient.IsAlive)
                    await ApplyImmediate(state, recipient, rule.Action, amount);
                int future = rule.Repeat - (rule.Delay == 0 ? 1 : 0);
                if (future > 0 && recipient.IsAlive)
                    await PagePendingPower.Queue(state, recipient, rule.Action, amount, Math.Max(1, rule.Delay), future);
                if (recipient.IsAlive)
                    PageResolutionPower.AddLine(state, $"{recipient.Name} · " + PageRuleText.Applied(rule with { Amount = amount }));
            }
        }
    }

    private static IEnumerable<Creature> Recipients(PagePlay state, PageRecipient recipient)
    {
        var combat = state.Self.CombatState;
        var enemies = state.Enemies.OfType<Creature>().Where(enemy => enemy.IsAlive && enemy.IsHittable);
        var allies = combat?.GetTeammatesOf(state.Self).Where(ally => ally.IsAlive) ?? [state.Self];
        return recipient switch
        {
            PageRecipient.Self => [state.Self],
            PageRecipient.Enemy => state.Foe is { } enemy ? [enemy] : enemies,
            PageRecipient.Enemies => enemies,
            PageRecipient.Allies => allies,
            PageRecipient.RandomEnemy => PickOne(state.Player, enemies),
            PageRecipient.Ally => PickOne(state.Player, allies),
            _ => [],
        };
    }

    private static Creature[] PickOne(Player player, IEnumerable<Creature> recipients)
    {
        var items = recipients.ToArray();
        return items.Length <= 1 ? items : [player.RunState.Rng.CombatCardGeneration.NextItem(items)!];
    }

    private static bool Matches(PagePlay state, PageRule rule)
    {
        var foe = state.Foe;
        int increase = rule.Threshold;
        return rule.Condition switch
        {
            PageCondition.Always => true,
            PageCondition.Unique => IndexState.IsUnique(state.Player),
            PageCondition.Emotion => EmotionLevel(state.Self) >= increase,
            PageCondition.EnemyBurn => foe?.GetPowerAmount<BurnPower>() >= increase,
            PageCondition.EnemySmoke => foe?.GetPowerAmount<SmokePower>() >= increase,
            PageCondition.EnemyTremor => foe?.GetPowerAmount<TremorPower>() >= increase,
            PageCondition.EnemyParalyzed => foe?.HasPower<PageParalysisPower>() == true,
            PageCondition.EnemyDefends => state.Intent(foe).Defends,
            PageCondition.LowHealth => state.Self.CurrentHp * 100L <= state.Self.MaxHp * (long)increase,
            PageCondition.EnemyLowHealth => foe != null && foe.CurrentHp * 100L <= foe.MaxHp * (long)increase,
            PageCondition.Spent => state.Spent >= increase,
            PageCondition.Fast => Speed(state.Self) >= increase,
            PageCondition.Faster => foe != null && Speed(state.Self) > state.Intent(foe).Speed - foe.GetPowerAmount<IndexBindPower>(),
            PageCondition.Focused => foe == state.Focus,
            PageCondition.HandSize => state.Hand.Count() >= increase,
            PageCondition.Marked => foe?.HasPower<PageFocusPower>() == true || IndexState.IsDirectiveTarget(foe),
            PageCondition.PreviousHit => state.Previous(foe),
            PageCondition.Resonated => state.Resonated || Resonance(state, foe),
            PageCondition.TotalDamage => state.TotalDamage >= increase,
            PageCondition.Discarded => state.DiscardCount >= Math.Max(1, increase),
            PageCondition.EmptyHand => !state.Hand.Any(),
            PageCondition.EnemyStaggered => foe != null && IsStaggered(foe),
            PageCondition.SteadyOwner => !IsStaggered(state.Self),
            _ => false,
        };
    }

    private static bool Resonance(PagePlay state, Creature? foe)
    {
        int tremor = foe?.GetPowerAmount<TremorPower>() ?? 0;
        bool resonance = tremor >= 2 && (tremor == Speed(state.Self) ||
            (state.Self.HasPower<PageResonancePower>() && tremor >= 4));
        state.Resonated |= resonance;
        return resonance;
    }

    private static bool IsContextAction(PageAction action) => action is
        PageAction.BleedBonus or PageAction.BorrowAttack or PageAction.Boundary or PageAction.CopyFirstDie or
        PageAction.DieBonus or PageAction.DiscardAll or PageAction.DiscardAmmo or PageAction.DiscardBonus or
        PageAction.DiscardCopies or PageAction.DiscardLow or PageAction.DiscardRandom or PageAction.DoubleStrength or
        PageAction.EmotionBonus or PageAction.EmptyCharge or PageAction.ExploitDefense or PageAction.Followup or
        PageAction.GuardFollowup or PageAction.HandBonus or PageAction.LastBonus or PageAction.Multiply or
        PageAction.NextBonus or PageAction.PageBonus or PageAction.Pressure or PageAction.Repeat or
        PageAction.RepeatChance or PageAction.ResonanceBonus or PageAction.SkipDice or PageAction.SpeedDamage or
        PageAction.SpendCharge or PageAction.SpendSmoke or PageAction.WarpBonus or PageAction.AllyBonus or
        PageAction.BankRolls or PageAction.ReleaseRolls or PageAction.EnemyEmotion or PageAction.ReadOpponent;

    private static async Task ApplyContext(PagePlay state, PageAction action, int amount)
    {
        switch (action)
        {
            case PageAction.PageBonus:
                state.PageBonus += amount;
                break;
            case PageAction.AllyBonus:
                state.DieBonus += amount * (state.Self.CombatState?.GetTeammatesOf(state.Self).Count(c => c.IsAlive) ?? 1);
                break;
            case PageAction.BankRolls:
                state.BankRolls += amount;
                break;
            case PageAction.ReleaseRolls:
                state.DieBonus += state.BankedPower;
                break;
            case PageAction.EnemyEmotion:
                int level = state.Foe == null ? 0 : EmotionLevel(state.Foe);
                state.DieBonus += Math.Min(5, Math.Max(level, state.Player.PlayerCombatState?.TurnNumber ?? 1)) * amount;
                break;
            case PageAction.ReadOpponent:
                state.PageBonus += Math.Min(amount, state.Intent(state.Foe).Single);
                break;
            case PageAction.DieBonus:
                state.DieBonus += amount;
                break;
            case PageAction.NextBonus:
                state.NextBonus += amount;
                break;
            case PageAction.LastBonus:
                state.LastBonus += amount;
                break;
            case PageAction.SkipDice:
                state.SkipDice += amount;
                break;
            case PageAction.Pressure:
                if (state.Card.Style == PageStyle.Individual) state.PressureBonus += amount;
                else state.DieBonus += amount;
                break;
            case PageAction.Multiply:
                state.DamagePercent += amount;
                break;
            case PageAction.Repeat:
                state.Repeats += amount;
                break;
            case PageAction.Boundary:
                if (state.Player.RunState.Rng.CombatCardGeneration.NextInt(state.Die.Low, state.Die.High + 1) >= state.Die.High)
                    state.DieBonus += amount;
                break;
            case PageAction.RepeatChance:
                for (int j = 0; j < amount; j++)
                {
                    if (state.Player.RunState.Rng.CombatCardGeneration.NextInt(2) != 0) break;
                    state.Repeats++;
                }
                break;
            case PageAction.CopyFirstDie:
                state.CopyFirstDie = true;
                break;
            case PageAction.DoubleStrength:
                state.DieBonus += state.Self.GetPowerAmount<StrengthPower>();
                break;
            case PageAction.EmotionBonus:
                state.PageBonus += (EmotionLevel(state.Self) / 2) * amount;
                break;
            case PageAction.BleedBonus:
                state.DieBonus += Math.Min(MaxBleedDamageStacks, state.Foe?.GetPowerAmount<BleedPower>() ?? 0) * amount;
                break;
            case PageAction.HandBonus:
                int handBonus = state.Hand.Count() * amount;
                if (state.Card.ResolvingDie.HasValue) state.DieBonus += handBonus;
                else state.PageBonus += handBonus;
                break;
            case PageAction.SpeedDamage:
                state.PageBonus += Math.Max(0, Speed(state.Self) - 3 + (state.Foe?.GetPowerAmount<IndexBindPower>() ?? 0)) * amount;
                break;
            case PageAction.ExploitDefense:
                if (state.Intent(state.Foe).Defends) state.PageBonus += amount;
                break;
            case PageAction.ResonanceBonus:
                if (Resonance(state, state.Foe)) state.PageBonus += amount;
                break;
            case PageAction.WarpBonus:
                state.PageBonus += state.Spent;
                break;
            case PageAction.SpendCharge:
                state.Spent = await Spend<ChargePower>(state, amount);
                break;
            case PageAction.EmptyCharge:
                state.Spent = await Spend<ChargePower>(state, state.Self.GetPowerAmount<ChargePower>());
                break;
            case PageAction.SpendSmoke:
                state.Spent = await Spend<SmokePower>(state, amount);
                break;
            case PageAction.DiscardLow:
            case PageAction.DiscardAll:
            case PageAction.DiscardRandom:
            case PageAction.DiscardAmmo:
            case PageAction.DiscardCopies:
                state.DiscardCount += await Discard(state, action, amount);
                break;
            case PageAction.DiscardBonus:
                state.PageBonus += state.DiscardCount * amount;
                break;
            case PageAction.BorrowAttack:
                var candidates = state.Hand.Where(card => card.Type == CardType.Attack).ToArray();
                if (candidates.Length != 0)
                {
                    var borrowed = state.Player.RunState.Rng.CombatCardGeneration.NextItem(candidates)!;
                    int value = borrowed is LorPage page ? page.FirstAttackAmount
                        : borrowed.DynamicVars.Values.OfType<MegaCrit.Sts2.Core.Localization.DynamicVars.DamageVar>()
                                  .Select(value => value.IntValue).FirstOrDefault();
                    state.NextBonus += Math.Min(20, value);
                }
                break;
            case PageAction.Followup:
                if (state.Foe is { } last && (last.IsDead || last.Monster?.NextMove?.Intents.Any(i => i is StunIntent) == true))
                {
                    foreach (var enemy in state.Enemies.OfType<Creature>().Where(enemy => enemy.IsAlive && enemy != last).Take(amount))
                    {
                        int dealt = await state.Card.Strike(state, enemy, PageDieKind.Slash, state.Card.FirstAttackAmount);
                        if (dealt > 0 && enemy.IsAlive)
                            await Apply<StaggerPower>(state, enemy, 10);
                    }
                }
                break;
            case PageAction.GuardFollowup:
                if (state.WonDefense && state.Foe is { IsAlive: true } target)
                    await state.Card.Strike(state, target, PageDieKind.Pierce, 8);
                break;
        }
    }

    internal static async Task ApplyImmediate(PagePlay state, Creature recipient, PageAction action, int amount)
    {
        if (!recipient.IsAlive)
            return;
        switch (action)
        {
            case PageAction.AbnormalitySpell:
                await LibraryPageTools.CastSpell(state, amount);
                break;
            case PageAction.Synchronize:
                await LibrarySynchronizationPower.Start(state, amount);
                break;
            case PageAction.EndSynchronization:
                recipient.GetPower<LibrarySynchronizationPower>()?.Desynchronize();
                break;
            case PageAction.PowerSeal:
                await Apply<LibrarySuppressedPower>(state, recipient, amount);
                break;
            case PageAction.PreserveBleed:
                await Apply<LibraryBleedLockPower>(state, recipient, amount);
                break;
            case PageAction.GiftTrap:
                await Apply<LibraryGiftPower>(state, recipient, amount);
                if (state.First(action)) await LibraryPageTools.Grant(state.Player, 910117, state.Card.IsUpgraded, free: true);
                break;
            case PageAction.HandTax:
                await Apply<LibraryHandTaxPower>(state, recipient, amount);
                break;
            case PageAction.SacrificeHp:
                await LibraryPageTools.Sacrifice(state, amount);
                break;
            case PageAction.StaggerPercent:
                await Apply<StaggerPower>(state, recipient, LibraryPageTools.StaggerFraction(recipient, amount));
                break;
            case PageAction.MaxHpDamage:
                await DirectDamage(state, recipient, Math.Min(50, Math.Max(1, recipient.MaxHp * amount / 100)));
                break;
            case PageAction.PurgeBuffs:
                foreach (var power in recipient.Powers.Where(power => power.Amount > 0 &&
                    power is StrengthPower or DexterityPower or GuardPower or DirectiveStrengthPower or DirectiveDexterityPower).ToArray())
                    await PowerCmd.Remove(power);
                break;
            case PageAction.HealPerOpponent:
                await CreatureCmd.Heal(recipient, amount * state.Enemies.OfType<Creature>().Count(enemy => enemy.IsAlive));
                break;
            case PageAction.DiscountRandom:
                var hand = state.Hand.Where(card => !card.EnergyCost.CostsX).ToList();
                for (int i = 0; i < amount && hand.Count > 0; i++)
                {
                    var selected = state.Player.RunState.Rng.CombatCardGeneration.NextItem(hand)!;
                    hand.Remove(selected);
                    LibraryPageTools.Discount(selected, 1);
                }
                break;
            case PageAction.FuneralEcho:
                if (state.Player.RunState.Rng.CombatCardGeneration.NextInt(2) == 0)
                    await DirectDamage(state, recipient, amount);
                else await Apply<StaggerPower>(state, recipient, amount);
                break;
            case PageAction.RandomAfflictions:
                var randomPower = state.Player.RunState.Rng.CombatCardGeneration.NextInt(5);
                var ailment = randomPower switch
                {
                    0 => PageAction.Paralyze, 1 => PageAction.Weak, 2 => PageAction.Bind,
                    3 => PageAction.Brittle, _ => PageAction.Fragile,
                };
                await ApplyImmediate(state, recipient, ailment, amount);
                break;
            case PageAction.WorsenIntent:
                await Apply<PageParalysisPower>(state, recipient, amount);
                break;
            case PageAction.HarmonyCost:
                await Apply<StaggerPower>(state, recipient, amount);
                await PagePendingPower.Queue(state, recipient, PageAction.TempStrength, 1, 1, 1);
                break;
            case PageAction.TeamDrawOnce:
            case PageAction.TeamEnergyOnce:
                if (state.First(action))
                    foreach (var ally in Recipients(state, PageRecipient.Allies).ToArray())
                        await ApplyImmediate(state, ally, action == PageAction.TeamDrawOnce ? PageAction.Draw : PageAction.Energy, amount);
                break;
            case PageAction.BorrowedLife:
                var participants = state.Self.CombatState?.Players ?? [];
                int echoes = participants.Count(player => player.Creature.IsDead);
                foreach (var ally in Recipients(state, PageRecipient.Allies).ToArray())
                {
                    await Apply<BufferPower>(state, ally, 1);
                    await Apply<GuardPower>(state, ally, 5);
                }
                if (echoes > 0)
                    foreach (var enemy in Recipients(state, PageRecipient.Enemies).ToArray())
                        await DirectDamage(state, enemy, echoes * 15);
                break;
            case PageAction.FinalRevelation:
                foreach (var ally in Recipients(state, PageRecipient.Allies).ToArray())
                {
                    await LibraryPageTools.Cleanse(ally);
                    await CreatureCmd.Heal(ally, 30);
                }
                foreach (var enemy in Recipients(state, PageRecipient.Enemies).ToArray())
                {
                    await LibraryPageTools.Stun(state.Choice, state.Self, enemy, state.Card);
                    await DirectDamage(state, enemy, 42);
                }
                break;
            case PageAction.Guard: await Apply<GuardPower>(state, recipient, amount); break;
            case PageAction.Bleed: await Apply<BleedPower>(state, recipient, amount); break;
            case PageAction.Burn: await Apply<BurnPower>(state, recipient, amount); break;
            case PageAction.Smoke: await Apply<SmokePower>(state, recipient, amount); break;
            case PageAction.Charge: await Apply<ChargePower>(state, recipient, amount); break;
            case PageAction.Stagger: await Apply<StaggerPower>(state, recipient, amount); break;
            case PageAction.Spirit: await Apply<SpiritPower>(state, recipient, amount); break;
            case PageAction.Corrosion: await Apply<CorrosionPower>(state, recipient, amount); break;
            case PageAction.Tremor: await Apply<TremorPower>(state, recipient, amount); break;
            case PageAction.Paralyze: await Apply<PageParalysisPower>(state, recipient, amount); break;
            case PageAction.Bind: await Apply<IndexBindPower>(state, recipient, amount); break;
            case PageAction.Weak: await Apply<WeakPower>(state, recipient, amount); break;
            case PageAction.Fragile: await Apply<IndexFragilePower>(state, recipient, amount); break;
            case PageAction.Brittle: await Apply<PageBrittlePower>(state, recipient, amount); break;
            case PageAction.Tempo: await Apply<PageTempoPower>(state, recipient, amount); break;
            case PageAction.Mark: await Apply<PageFocusPower>(state, recipient, amount); break;
            case PageAction.Seal: await Apply<PageSealPower>(state, recipient, amount); break;
            case PageAction.TempStrength: await Apply<DirectiveStrengthPower>(state, recipient, amount); break;
            case PageAction.TempDexterity: await Apply<DirectiveDexterityPower>(state, recipient, amount); break;
            case PageAction.BleedBoost: await Apply<PageBleedBoostPower>(state, recipient, amount); break;
            case PageAction.BurnBoost: await Apply<PageBurnBoostPower>(state, recipient, amount); break;
            case PageAction.SlashBleed: await Apply<PageSlashBleedPower>(state, recipient, amount); break;
            case PageAction.BluntStagger: await Apply<PageBluntStaggerPower>(state, recipient, amount); break;
            case PageAction.PierceBoost: await Apply<PagePiercePower>(state, recipient, amount); break;
            case PageAction.SlashBoost: await Apply<PageSlashPower>(state, recipient, amount); break;
            case PageAction.TuneResonance: await Apply<PageResonancePower>(state, recipient, amount); break;
            case PageAction.RedMist: await Apply<RedMistManifestationPower>(state, recipient, amount); break;
            case PageAction.PuppetThread:
                await Apply<BufferPower>(state, PickOne(state.Player, Recipients(state, PageRecipient.Allies)).FirstOrDefault() ?? recipient, 1);
                break;
            case PageAction.Tenacity: await Apply<PageTenacityPower>(state, recipient, amount); break;
            case PageAction.EnergyDebt: await Apply<PageEnergyDebtPower>(state, recipient, amount); break;
            case PageAction.EmotionBurn: await Apply<BurnPower>(state, recipient, EmotionLevel(state.Self) + 2); break;
            case PageAction.BleedFromSmoke:
                await Apply<BleedPower>(state, recipient, recipient.GetPowerAmount<SmokePower>() / amount);
                break;
            case PageAction.SetTremor:
                await Apply<TremorPower>(state, recipient, amount - recipient.GetPowerAmount<TremorPower>());
                break;
            case PageAction.Interrupt:
                await LibraryPageTools.Stun(state.Choice, state.Self, recipient, state.Card);
                break;
            case PageAction.Quench:
                await Reduce<BurnPower>(state, recipient, amount);
                break;
            case PageAction.Cleanse:
                foreach (var power in recipient.Powers.Where(p => p.Type == MegaCrit.Sts2.Core.Entities.Powers.PowerType.Debuff && p.Amount > 1).ToArray())
                    await PowerCmd.ModifyAmount(state.Choice, power, -(power.Amount / 2), state.Self, state.Card);
                break;
            case PageAction.Steady:
                await Reduce<StaggerPower>(state, recipient, amount * 3);
                await CreatureCmd.GainBlock(recipient, amount, ValueProp.Unpowered, null, fast: true);
                break;
            case PageAction.Emotion:
                // 牌面明写的收集效果独立于出牌奖励。
                if (state.Self.Powers.OfType<IEmotionLevel>().FirstOrDefault() is { } floor)
                    await floor.GainBonus(state.Choice, state.Card, amount);
                else await GainEmotion(state, amount);
                break;
            case PageAction.Heal:
                await CreatureCmd.Heal(recipient, amount);
                break;
            case PageAction.LifeSteal:
                if (state.LastDamage > 0)
                    await CreatureCmd.Heal(recipient, Math.Max(1, state.LastDamage * amount / 100));
                break;
            case PageAction.HealFromBleed:
                if ((state.Foe?.GetPowerAmount<BleedPower>() ?? 0) is > 0 and var bleed)
                    await CreatureCmd.Heal(recipient, Math.Min(8, bleed * amount));
                break;
            case PageAction.TrueDamage:
                await DirectDamage(state, recipient, amount);
                break;
            case PageAction.EchoDamage:
                await DirectDamage(state, recipient, state.LastDamage * amount / 100);
                break;
            case PageAction.SelfDamage:
                await DirectDamage(state, recipient, amount);
                break;
            case PageAction.Energy:
                if (recipient.Player is { } energized) await PlayerCmd.GainEnergy(amount, energized);
                break;
            case PageAction.LoseEnergy:
                if (recipient.Player is { } drain) await PlayerCmd.LoseEnergy(amount, drain);
                break;
            case PageAction.Draw:
                if (recipient.Player is { } drawing) await CardPileCmd.Draw(state.Choice, amount, drawing);
                break;
            case PageAction.Ammo:
                for (int j = 0; j < amount; j++)
                    await Create(state, 602020 + state.Player.RunState.Rng.CombatCardGeneration.NextInt(3), false);
                break;
            case PageAction.AmmoBuff:
                if (amount == 1) await Apply<PageArmorPiercingPower>(state, recipient, 1);
                if (amount == 2) await Apply<PageFrostAmmoPower>(state, recipient, 1);
                if (amount == 3) await Apply<PageFireAmmoPower>(state, recipient, 1);
                break;
            case PageAction.Create:
            case PageAction.CreateFree:
                await Create(state, amount, action == PageAction.CreateFree);
                break;
            case PageAction.CreateFreeNext:
                await PagePendingPower.Queue(state, recipient, PageAction.CreateFree, amount, 1, 1);
                break;
            case PageAction.CopyHighest:
                if (state.Hand.OrderByDescending(card => card.EnergyCost.Canonical).FirstOrDefault() is { } best)
                    CardCmd.PreviewCardPileAdd(await CardPileCmd.AddGeneratedCardToCombat(best.CreateClone(), PileType.Hand, state.Player));
                break;
            case PageAction.HandDiscount:
                foreach (var card in state.Hand.ToArray())
                {
                    card.EnergyCost.AddThisTurn(-amount, reduceOnly: true);
                    card.InvokeEnergyCostChanged();
                }
                break;
            case PageAction.DiscountCopies:
            case PageAction.DiscountNamed:
                ModifyMatchingCosts(state, action, amount);
                break;
            case PageAction.FetchCopies:
                if (state.Player.PlayerCombatState is { } pcs)
                {
                    var copies = pcs.DrawPile.Cards.Where(card => card.Id == state.Card.Id).Take(amount).ToArray();
                    foreach (var card in copies.Take(Math.Max(0, CardPile.MaxCardsInHand - pcs.Hand.Cards.Count)))
                        CardCmd.PreviewCardPileAdd(await CardPileCmd.Add(card, PileType.Hand));
                }
                break;
            case PageAction.Contract:
                if (await Apply<PageContractPower>(state, recipient, 1) is { } contract)
                    contract.Add(amount);
                break;
            case PageAction.Trigram:
                await PageTrigramPower.Use(state, amount);
                break;
            case PageAction.InvokeTrigram:
                if (recipient.GetPower<PageTrigramPower>() is { } trigram)
                    await PageTrigramPower.Perform(state, trigram.Current);
                else
                    await Apply<PageTempoPower>(state, recipient, 2);
                break;
            case PageAction.LiberateBlade:
                if (!recipient.HasPower<BladeLiberationPower>())
                {
                    await PageRuntime.UnlockBlade(recipient);
                    await Apply<BladeLiberationPower>(state, recipient, 1);
                }
                break;
            case PageAction.Formation:
                var cards = CombatManager.Instance.History.CardPlaysStarted
                    .Where(entry => entry.HappenedThisTurn(state.Self.CombatState))
                    .Select(entry => entry.CardPlay.Card).OfType<LorPage>()
                    .Where(card => card.Owner == state.Player && card.IsUnion).DistinctBy(card => card.Id);
                int team = Math.Max(1, cards.Count());
                if (amount == 1) state.PageBonus += team * 3;
                if (amount == 2) await Apply<GuardPower>(state, recipient, team * 3);
                if (amount == 3) await Apply<DirectiveStrengthPower>(state, recipient, team * 2);
                break;
            case PageAction.Directive:
                switch (state.Player.RunState.Rng.CombatCardGeneration.NextInt(3))
                {
                    case 0: await Apply<GuardPower>(state, recipient, 5); break;
                    case 1: await Apply<PageTempoPower>(state, recipient, 3); break;
                    case 2: await Apply<DirectiveStrengthPower>(state, recipient, 3); break;
                }
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(action), action, "未接入书页效果");
        }
    }

    internal static Task<T?> Apply<T>(PagePlay state, Creature recipient, int amount, bool silent = false)
        where T : PowerModel => amount == 0 ? Task.FromResult<T?>(null)
            : PowerCmd.Apply<T>(state.Choice, recipient, amount, state.Self, state.Card, silent);

    private static async Task<int> Spend<T>(PagePlay state, int amount) where T : PowerModel
    {
        if (amount <= 0 || state.Self.GetPower<T>() is not { } power || power.Amount < amount)
            return 0;
        await PowerCmd.ModifyAmount(state.Choice, power, -amount, state.Self, state.Card);
        return amount;
    }

    private static Task Reduce<T>(PagePlay state, Creature recipient, int amount) where T : PowerModel =>
        recipient.GetPower<T>() is { } power
            ? PowerCmd.ModifyAmount(state.Choice, power, -Math.Min(power.Amount, amount), state.Self, state.Card)
            : Task.CompletedTask;

    private static async Task<int> Discard(PagePlay state, PageAction action, int amount)
    {
        var hand = state.Hand.ToList();
        if (action == PageAction.DiscardRandom)
        {
            var random = new List<CardModel>();
            while (random.Count < amount && hand.Count != 0)
            {
                var card = state.Player.RunState.Rng.CombatCardGeneration.NextItem(hand)!;
                random.Add(card);
                hand.Remove(card);
            }
            hand = random;
        }
        else if (action == PageAction.DiscardLow)
            hand = hand.OrderBy(card => card.EnergyCost.GetWithModifiers(CostModifiers.Local)).Take(amount).ToList();
        else if (action == PageAction.DiscardAmmo)
            hand = hand.OfType<LorPage>().Where(page => page.IsAmmo).Take(amount).Cast<CardModel>().ToList();
        else if (action == PageAction.DiscardCopies)
            hand = hand.Where(card => card.Id == state.Card.Id).Take(amount).ToList();

        await CardCmd.Discard(state.Choice, hand);
        return hand.Count;
    }

    private static async Task Create(PagePlay state, int id, bool free)
    {
        var model = PageRuntime.FindCombatPage(id);
        int copyLimit = model.Has(PageSetting.Fabric) ? 3 : id == 512006 ? 1 : int.MaxValue;
        if (state.Player.PlayerCombatState?.AllCards.Count(c => c.Id == model.Id) >= copyLimit)
            return;
        var card = state.Self.CombatState?.CreateCard(model, state.Player);
        if (card == null)
            return;
        if (state.Card.IsUpgraded && card.IsUpgradable)
            CardCmd.Upgrade(card);
        if (free)
            card.EnergyCost.SetThisTurnOrUntilPlayed(0, reduceOnly: true);
        CardCmd.PreviewCardPileAdd(await CardPileCmd.AddGeneratedCardToCombat(card, PileType.Hand, state.Player));
    }

    private static void ModifyMatchingCosts(PagePlay state, PageAction action, int amount)
    {
        if (action == PageAction.DiscountCopies && state.Player.PlayerCombatState is { } combat)
        {
            foreach (var card in combat.AllCards.Where(card => card != state.Card && card.Id == state.Card.Id))
            {
                card.EnergyCost.AddThisCombat(-amount, reduceOnly: true);
                card.InvokeEnergyCostChanged();
            }
        }
        else
        {
            foreach (var card in state.Hand.OfType<LorPage>().Where(card => card.SourceId == amount))
            {
                card.EnergyCost.AddThisTurnOrUntilPlayed(-1, reduceOnly: true);
                card.InvokeEnergyCostChanged();
            }
        }
    }

    private static Task DirectDamage(PagePlay state, Creature target, int damage) =>
        damage > 0
            ? CreatureCmd.Damage(state.Choice, target, damage, ValueProp.Unpowered | ValueProp.Unblockable,
                                 target == state.Self ? null : state.Self, state.Card, state.Play)
            : Task.CompletedTask;

    private static async Task FireAmmo(PagePlay state, Creature target)
    {
        if (state.Self.GetPower<PageArmorPiercingPower>() is { } armor)
        {
            await Apply<IndexFragilePower>(state, target, 2);
            await PowerCmd.Decrement(armor);
        }
        if (state.Self.GetPower<PageFrostAmmoPower>() is { } frost)
        {
            await Apply<PageParalysisPower>(state, target, 2);
            await PowerCmd.Decrement(frost);
        }
        if (state.Self.GetPower<PageFireAmmoPower>() is { } fire)
        {
            await Apply<BurnPower>(state, target, 4);
            await PowerCmd.Decrement(fire);
        }
    }
}
