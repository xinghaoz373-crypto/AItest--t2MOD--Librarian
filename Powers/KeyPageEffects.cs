using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using T2Mod.Cards;
using T2Mod.Characters.KeyPages;

namespace T2Mod.Powers;

internal static class KeyPageEffects
{
    internal static async Task Apply(KeyPageStatusPower core, PlayerChoiceContext ctx, KeyEffect effect,
        int amount, Creature target, KeySignal signal)
    {
        var owner = core.Owner;
        if (amount == 0 || target.IsDead) return;

        Task Power<T>(int layers) where T : PowerModel => layers > 0
            ? PowerCmd.Apply<T>(ctx, target, layers, owner, null) : Task.CompletedTask;
        Task Block(int block) => CreatureCmd.GainBlock(target, block, ValueProp.Unpowered, null, fast: true);
        Task Heal(int heal) => CreatureCmd.Heal(target, heal);
        switch (effect)
        {
            case KeyEffect.Strength: await Power<DirectiveStrengthPower>(amount); break;
            case KeyEffect.Dexterity: await Power<DirectiveDexterityPower>(amount); break;
            case KeyEffect.Guard: await Power<GuardPower>(amount); break;
            case KeyEffect.Tempo: await Power<PageTempoPower>(amount); break;
            case KeyEffect.Spirit: await Power<KeyPoisePower>(amount); break;
            case KeyEffect.Burn: await Power<BurnPower>(amount); break;
            case KeyEffect.BleedNext: await Power<BleedNextTurnPower>(amount); break;
            case KeyEffect.Stagger: await Power<StaggerPower>(amount); break;
            case KeyEffect.Weak: await Power<WeakPower>(amount); break;
            case KeyEffect.Fragile: await Power<IndexFragilePower>(amount); break;
            case KeyEffect.Brittle: await Power<PageBrittlePower>(amount); break;
            case KeyEffect.Paralyze: await Power<PageParalysisPower>(amount); break;
            case KeyEffect.Block: await Block(amount); break;
            case KeyEffect.Heal: await Heal(amount); break;
            case KeyEffect.HealPct: await Heal(Math.Clamp(target.MaxHp * amount / 100, 1, amount)); break;
            case KeyEffect.Draw:
                if (target.Player is { } drawing) await CardPileCmd.Draw(ctx, amount, drawing);
                break;
            case KeyEffect.Restore:
                if (target.Player is { PlayerCombatState: { } combat } restoring && combat.Hand.Cards.Count < amount)
                    await CardPileCmd.Draw(ctx, amount - combat.Hand.Cards.Count, restoring);
                break;
            case KeyEffect.Energy:
                if (target.Player is { } energized) await PlayerCmd.GainEnergy(amount, energized);
                break;
            case KeyEffect.Damage:
                await CreatureCmd.Damage(ctx, target, amount, ValueProp.Unpowered | ValueProp.Unblockable, owner, null, null);
                break;
            case KeyEffect.NextStrength: core.Queue(KeyEffect.Strength, amount); break;
            case KeyEffect.NextDexterity: core.Queue(KeyEffect.Dexterity, amount); break;
            case KeyEffect.NextGuard: core.Queue(KeyEffect.Guard, amount); break;
            case KeyEffect.NextEnergy: core.Queue(KeyEffect.Energy, amount); break;
            case KeyEffect.NextDraw: core.Queue(KeyEffect.Draw, amount); break;
            case KeyEffect.NextBlock: core.Queue(KeyEffect.Block, amount); break;
            case KeyEffect.NextSpirit: core.Queue(KeyEffect.Spirit, amount); break;
            case KeyEffect.CleanStagger:
                if (target.GetPower<StaggerPower>() is { } stagger)
                {
                    int cleared = amount > 0 ? Math.Min(amount, stagger.Amount) : Math.Max(1, stagger.Amount / -amount);
                    await PowerCmd.ModifyAmount(ctx, stagger, -cleared, owner, null);
                }
                break;
            case KeyEffect.CleanOnStun:
                if (target.GetPower<StaggerPower>() is { } accumulated)
                    await PowerCmd.ModifyAmount(ctx, accumulated, -accumulated.Amount, owner, null);
                break;
            case KeyEffect.CleanBurn:
                if (target.GetPower<BurnPower>() is { } burn) await PowerCmd.Remove(burn);
                break;
            case KeyEffect.CleanOne:
                var debuff = core.Pick(target.Powers.Where(power => power is WeakPower or PageBrittlePower or IndexBindPower), 1).FirstOrDefault();
                if (debuff != null) await PowerCmd.Remove(debuff);
                break;
            case KeyEffect.Create:
                if (target.Player is { } receiving) await Grant(receiving, amount);
                break;
            case KeyEffect.Ammo:
                for (int i = 0; i < amount; i++) await GrantAmmo(core);
                break;
            case KeyEffect.Recycle:
                if (amount == 1) core.QueueAmmo(1);
                else if (signal.Card is { } spentCard)
                {
                    var copy = spentCard.CreateClone();
                    copy.AddKeyword(CardKeyword.Ethereal);
                    var added = await CardPileCmd.AddGeneratedCardToCombat(copy, PileType.Discard, core.Player);
                    CardCmd.PreviewCardPileAdd(added);
                }
                break;
            case KeyEffect.LowStart:
                if (amount < 0) await CreatureCmd.LoseBlock(ctx, target, Math.Min(-amount, target.Block), target);
                else if (target.CurrentHp > 1)
                    await CreatureCmd.Damage(ctx, target, Math.Min(amount, target.CurrentHp - 1),
                        ValueProp.Unpowered | ValueProp.Unblockable, null, null, null);
                break;
            case KeyEffect.Discount:
                var card = core.Pick(Hand(core).Where(card => !card.EnergyCost.CostsX &&
                    card.EnergyCost.GetWithModifiers(CostModifiers.All) > 0), 1).FirstOrDefault();
                if (card != null) LibraryPageTools.Discount(card, amount);
                break;
            case KeyEffect.PickDie:
                core.SetDirectiveDie(core.Player.RunState.Rng.CombatCardGeneration.NextInt(3));
                break;
            case KeyEffect.Blade:
                await Power<BladeLiberationPower>(1);
                break;
            case KeyEffect.Redirect:
                await core.SetMark(ctx, amount);
                break;
            case KeyEffect.Dash:
                core.AddDash(amount);
                break;
            case KeyEffect.Stance:
                core.StartStance(core.Player.RunState.Rng.CombatCardGeneration.NextInt(4));
                await Grant(core.Player, ModelDb.Card<KeyStanceCard>());
                break;
            case KeyEffect.Trigrams:
                await Grant(core.Player, 701021 + (core.Round - 1) % 4);
                break;
            case KeyEffect.Contract:
                if (target.Player != null && await PowerCmd.Apply<PageContractPower>(ctx, target, 1, owner, null) is { } contract)
                    contract.Add(1 + core.Player.RunState.Rng.CombatCardGeneration.NextInt(5));
                break;
            case KeyEffect.Puppet:
                await Power<KeyThreadPower>(amount);
                break;
            case KeyEffect.AshGuard:
                await Power<GuardPower>(amount);
                await Power<KeyPoisePower>(amount);
                break;
            case KeyEffect.WoundStats:
                int tiers = Math.Min(amount, core.LostAllies);
                await Power<DirectiveStrengthPower>(tiers);
                await Power<DirectiveDexterityPower>(tiers);
                break;
            case KeyEffect.StaggerStats:
                int recovered = Math.Min(amount, core.StaggerClears);
                await Power<DirectiveStrengthPower>(recovered);
                await Power<DirectiveDexterityPower>(recovered);
                break;
            case KeyEffect.WoundedTempo: await Power<PageTempoPower>(Math.Min(amount, core.WoundedTiers)); break;
            case KeyEffect.WoundedStrength: await Power<DirectiveStrengthPower>(Math.Min(amount, core.WoundedTiers)); break;
            case KeyEffect.WoundedDexterity: await Power<DirectiveDexterityPower>(Math.Min(amount, core.WoundedTiers)); break;
            case KeyEffect.BlockBreak:
                if (target.Block > 0) await CreatureCmd.LoseBlock(ctx, target, Math.Min(amount, target.Block), owner);
                break;
            case KeyEffect.BurnMark:
                core.MarkBurn(core.Pick(Hand(core).OfType<LorPage>().Where(page => page.CanApplyBurn), amount));
                break;
            case KeyEffect.BurnSpread:
                await Power<BurnPower>(amount);
                core.Spark(target);
                break;
            case KeyEffect.ResolveHeat:
                int layers = amount == 3 ? owner.GetPowerAmount<SmokePower>() / 3 : target.GetPowerAmount<BurnPower>() / 2;
                await Power<StaggerPower>(Math.Min(amount, layers));
                break;
            case KeyEffect.TrackHealing:
                int before = target.CurrentHp;
                await Heal(amount);
                core.AddHealing(target.CurrentHp - before);
                break;
            case KeyEffect.SafetyNet:
                core.Queue(KeyEffect.Create, 614006);
                break;
            case KeyEffect.Mirror:
                if (core.Pick(core.Team.Where(ally => ally != owner), 1).FirstOrDefault() is { } friend)
                {
                    if (signal.Power is DirectiveStrengthPower) await PowerCmd.Apply<DirectiveStrengthPower>(ctx, friend, amount, owner, null);
                    if (signal.Power is DirectiveDexterityPower) await PowerCmd.Apply<DirectiveDexterityPower>(ctx, friend, amount, owner, null);
                    if (signal.Power is GuardPower) await PowerCmd.Apply<GuardPower>(ctx, friend, amount, owner, null);
                    if (signal.Power is KeyPoisePower) await PowerCmd.Apply<KeyPoisePower>(ctx, friend, amount, owner, null);
                }
                break;
            case KeyEffect.Breath:
                switch (core.Player.RunState.Rng.CombatCardGeneration.NextInt(4))
                {
                    case 0: await Power<WeakPower>(1); break;
                    case 1: await Power<PageParalysisPower>(1); break;
                    case 2: await Power<StaggerPower>(2); break;
                    default: await Apply(core, ctx, KeyEffect.CleanStagger, 2, owner, signal); break;
                }
                break;
            case KeyEffect.RandomBooster:
                switch (core.Player.RunState.Rng.CombatCardGeneration.NextInt(4))
                {
                    case 0: await Power<DirectiveStrengthPower>(1); break;
                    case 1: await Power<DirectiveDexterityPower>(1); break;
                    case 2: await Power<PageTempoPower>(2); break;
                    default: await Power<IndexFragilePower>(1); break;
                }
                break;
        }
    }

    internal static async Task Revive(KeyPageStatusPower core, KeyEffect effect, int amount)
    {
        var owner = core.Owner;
        var ctx = new ThrowingPlayerChoiceContext();
        if (effect == KeyEffect.RecoverCharge && owner.GetPower<ChargePower>() is { } charge)
        {
            int healing = Math.Min(18, charge.Amount * amount);
            await PowerCmd.Remove(charge);
            await CreatureCmd.Heal(owner, 1 + healing);
            return;
        }
        if (effect == KeyEffect.SafetyNet)
        {
            if (core.Relic is { } relic) relic.LastStandUsed = true;
            await CreatureCmd.Heal(owner, amount);
            if (owner.GetPower<StaggerPower>() is { } stagger) await PowerCmd.Remove(stagger);
            return;
        }
        await CreatureCmd.Heal(owner, 1);
        await PowerCmd.Apply<GuardPower>(ctx, owner, amount, owner, null);
    }

    internal static string PendingText(KeyEffect effect, int amount) => effect switch
    {
        KeyEffect.Strength => $"{amount} 临时力量", KeyEffect.Dexterity => $"{amount} 临时敏捷",
        KeyEffect.Guard => $"{amount} 守护", KeyEffect.Block => $"{amount} 格挡",
        KeyEffect.Energy => $"{amount} 能量", KeyEffect.Draw => $"抽 {amount} 张",
        KeyEffect.Spirit => $"{amount} 振奋", KeyEffect.Create => $"获得「{Find(amount)?.Title ?? "书页"}」",
        _ => "核心书页效果",
    };

    private static IEnumerable<CardModel> Hand(KeyPageStatusPower core) => core.Player.PlayerCombatState?.Hand.Cards ?? [];

    internal static Task GrantAmmo(KeyPageStatusPower core) => Grant(core.Player,
        602020 + core.Player.RunState.Rng.CombatCardGeneration.NextInt(3));

    private static CardModel? Find(int id) => id switch
    {
        706001 => ModelDb.Card<KeyFairyCard>(),
        611042 => ModelDb.Card<KeyDirectiveCard>(),
        _ => LibrarySpecialRegistry.Find(id) ?? LorPageRegistry.Find(id),
    };

    private static Task Grant(Player player, int id) => Find(id) is { } card ? Grant(player, card) : Task.CompletedTask;

    internal static async Task Grant(Player player, CardModel model)
    {
        if (player.PlayerCombatState is not { } combat || player.Creature.CombatState is not { } state || player.Creature.IsDead)
            return;
        var card = state.CreateCard(model, player);
        card.AddKeyword(CardKeyword.Ethereal);
        if (model is not LorPage { IsAmmo: true } && model is not KeyStanceCard) card.AddKeyword(CardKeyword.Exhaust);
        var pile = combat.Hand.Cards.Count < CardPile.MaxCardsInHand ? PileType.Hand : PileType.Draw;
        var added = await CardPileCmd.AddGeneratedCardToCombat(card, pile, player, CardPilePosition.Top);
        if (pile == PileType.Hand) CardCmd.PreviewCardPileAdd(added);
    }
}
