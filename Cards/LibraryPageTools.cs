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
using MegaCrit.Sts2.Core.ValueProps;
using T2Mod.Powers;

namespace T2Mod.Cards;

internal static class LibraryPageTools
{
    internal static async Task Grant(Player player, int id, bool upgrade = false, bool free = false)
    {
        var canonical = LibrarySpecialRegistry.Find(id)
            ?? throw new ArgumentOutOfRangeException(nameof(id), id, "找不到衍生书页");
        var pcs = player.PlayerCombatState;
        if (pcs == null || !player.Creature.IsAlive || player.Creature.CombatState == null ||
            CombatManager.Instance.IsOverOrEnding ||
            !LibrarianExclusiveCards.AvailableTo(player, [canonical]).Any())
            return;

        var card = player.Creature.CombatState.CreateCard(canonical, player);
        if (upgrade && card.IsUpgradable) CardCmd.Upgrade(card);
        if (free) card.EnergyCost.SetThisCombat(0, reduceOnly: true);
        var pile = pcs.Hand.Cards.Count < CardPile.MaxCardsInHand ? PileType.Hand : PileType.Draw;
        var result = await CardPileCmd.AddGeneratedCardToCombat(card, pile, player, CardPilePosition.Top);
        if (pile == PileType.Hand) CardCmd.PreviewCardPileAdd(result);
    }

    internal static void Discount(CardModel card, int amount)
    {
        if (card.EnergyCost.CostsX) return;
        card.EnergyCost.AddThisTurnOrUntilPlayed(-amount, reduceOnly: true);
        card.InvokeEnergyCostChanged();
    }

    internal static async Task Cleanse(Creature target)
    {
        foreach (var power in target.Powers.Where(power => power.Type == PowerType.Debuff).ToArray())
            await PowerCmd.Remove(power);
    }

    internal static bool IsStunned(Creature target)
        => target.Monster?.NextMove?.Intents.Any(i => i is StunIntent) == true;

    internal static int StaggerFraction(Creature target, int percent)
        => Math.Max(1, (int)((long)Math.Max(1, target.CurrentHp - target.GetPowerAmount<StaggerPower>()) * percent / 100));

    internal static async Task<bool> Stun(PlayerChoiceContext ctx, Creature? applier, Creature target, CardModel? source)
    {
        if (!target.IsAlive) return false;
        if (IsStunned(target)) return true;
        LorPage.CancelMove(target);
        if (!IsStunned(target)) return false;

        await PowerCmd.Apply<PageInterruptedPower>(ctx, target, 1, applier, source, silent: true);
        await LibraryBookPower.Staggered(ctx, applier, target, source);
        return true;
    }

    internal static async Task CastSpell(PagePlay play, int id)
    {
        var owner = play.Self;
        var player = play.Player;
        var ctx = play.Choice;
        var enemies = play.Enemies.OfType<Creature>().Where(e => e.IsAlive).ToArray();
        var allies = owner.CombatState?.GetTeammatesOf(owner).Where(e => e.IsAlive).ToArray() ?? [owner];

        switch (id)
        {
            case 1100006:
                int previous = owner.GetPowerAmount<LibraryReprisePower>();
                if (previous > 0)
                    await PowerCmd.Apply<LibraryRestoreNextPower>(ctx, owner, previous, owner, play.Card);
                PlayerCmd.EndTurn(player, false);
                break;
            case 1100011:
                var spent = play.Hand.ToArray();
                foreach (var card in spent) await CardCmd.Exhaust(ctx, card);
                await PowerCmd.Apply<LibraryVoidPower>(ctx, owner, spent.Length, owner, play.Card);
                break;
            case 1100012:
                await Sacrifice(play, 15);
                foreach (var enemy in enemies) await PageCombat.Apply<IndexBindPower>(play, enemy, 5);
                break;
            case 1100013:
                await Sacrifice(play, 10);
                await PageCombat.Apply<PageTempoPower>(play, owner, 5);
                break;
            case 1100014:
                int protection = Math.Max(1, owner.CurrentHp - 1);
                await PageCombat.Apply<GuardPower>(play, owner, Math.Min(25, protection));
                await PagePendingPower.Queue(play, owner, PageAction.Heal, Math.Min(48, owner.MaxHp * 40 / 100), 1, 1);
                PlayerCmd.EndTurn(player, false);
                break;
            case 1100015:
                if (play.Foe is { IsAlive: true } marked)
                {
                    await Stun(ctx, owner, marked, play.Card);
                    await PageCombat.Apply<LibraryEmeraldPower>(play, marked, 2);
                }
                break;
            case 1100016:
                foreach (var card in play.Hand.ToArray()) Discount(card, 99);
                break;
            case 1100017:
                await Sacrifice(play, 5);
                await PlayerCmd.GainEnergy(1, player);
                break;
            case 1100018:
                await Sacrifice(play, 5);
                await PageCombat.Apply<LibraryStaggerEdgePower>(play, owner, 6);
                break;
            case 1100019:
            case 1100020:
                bool blessed = id == 1100020 || LibraryBookPower.Has(owner, "WhiteNight_Red");
                var weakest = allies.MinBy(ally => (double)ally.CurrentHp / ally.MaxHp) ?? owner;
                await CreatureCmd.Heal(weakest, blessed ? 12 : 6);
                await PageCombat.Apply<DirectiveDexterityPower>(play, weakest, blessed ? 3 : 2);
                break;
            case 1100023:
                await PageCombat.Apply<DirectiveStrengthPower>(play, owner, 6);
                await PageCombat.Apply<GuardPower>(play, owner, 6);
                break;
            case 1100024:
                await CardPileCmd.Draw(ctx, 4, player);
                foreach (var card in play.Hand.OrderByDescending(c => c.EnergyCost.Canonical).Take(2).ToArray())
                    Discount(card, 2);
                break;
            case 1100025:
                await PageCombat.Apply<LibraryAttackEdgePower>(play, owner, 5);
                await CreatureCmd.Heal(owner, 11);
                break;
            case 1100026:
                foreach (var ally in allies)
                {
                    await CreatureCmd.GainBlock(ally, 15, ValueProp.Unpowered, null, fast: true);
                    if (ally.Player is { } friend) await PlayerCmd.GainEnergy(2, friend);
                }
                break;
            case 1100027:
                var selected = play.Hand.Where(card => !card.EnergyCost.CostsX)
                    .OrderByDescending(card => card.EnergyCost.Canonical).FirstOrDefault();
                if (selected != null)
                {
                    var candidates = LibrarianExclusiveCards.AvailableTo(player, player.Character.CardPool.AllCards)
                        .Where(c => c.Rarity == CardRarity.Rare && c.Type == selected.Type && c.Id != selected.Id).ToArray();
                    if (candidates.Length == 0) break;
                    await CardCmd.Exhaust(ctx, selected);
                    var combat = owner.CombatState!;
                    var canonical = player.RunState.Rng.CombatCardGeneration.NextItem(candidates)!;
                    var result = combat.CreateCard(canonical, player);
                    result.EnergyCost.SetThisCombat(0, reduceOnly: true);
                    CardCmd.PreviewCardPileAdd(await CardPileCmd.AddGeneratedCardToCombat(result, PileType.Hand, player));
                }
                break;
        }
    }

    internal static async Task Sacrifice(PagePlay play, int percent)
    {
        int life = Math.Max(1, play.Self.CurrentHp * percent / 100);
        await CreatureCmd.Damage(play.Choice, play.Self, life, ValueProp.Unpowered | ValueProp.Unblockable,
            null, play.Card, play.Play);
    }
}
