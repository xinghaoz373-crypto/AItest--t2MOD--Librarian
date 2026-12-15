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

internal readonly record struct BookFrame(LibraryBookPower Aura, OpenBook Book, PlayerChoiceContext Choice,
    BookSignal Signal, Creature Target)
{
    internal CardModel Source => Book.Source;
    internal Creature Self => Book.Source.Owner.Creature;
    internal Player Player => Book.Source.Owner;
    internal IEnumerable<CardModel> Hand => Player.PlayerCombatState?.Hand.Cards ?? [];
    internal int Turn => Player.PlayerCombatState?.TurnNumber ?? 0;

    internal Task<T?> Apply<T>(Creature creature, int amount) where T : PowerModel
        => amount == 0 || !creature.IsAlive ? Task.FromResult<T?>(null)
            : PowerCmd.Apply<T>(Choice, creature, amount, Self, Source);

    internal async Task Damage(Creature creature, int amount)
    {
        if (amount > 0 && creature.IsAlive && !CombatManager.Instance.IsOverOrEnding)
            await CreatureCmd.Damage(Choice, creature, amount, ValueProp.Unpowered | ValueProp.Unblockable,
                Self.IsAlive && creature != Self ? Self : null, Source, null);
    }
}

internal static class LibraryBookEffects
{
    internal static async Task Execute(BookFrame frame, BookEffect effect, int amount)
    {
        var book = frame.Book;
        var target = frame.Target;
        var self = frame.Self;
        var signal = frame.Signal;
        // 致死一击也要标记、推进路线和结算持有者的收益。状态与伤害各自跳过倒下的目标。
        if (!target.IsAlive && effect is not (BookEffect.Focus or BookEffect.FollowRoute or BookEffect.Greedy
            or BookEffect.LastFlame or BookEffect.Lantern or BookEffect.Spring or BookEffect.Harvest))
            return;
        switch (effect)
        {
            case BookEffect.AttackEdge: await frame.Apply<LibraryAttackEdgePower>(target, amount); break;
            case BookEffect.BurnEdge: await frame.Apply<LibraryBurnEdgePower>(target, amount); break;
            case BookEffect.StaggerEdge: await frame.Apply<LibraryStaggerEdgePower>(target, amount); break;
            case BookEffect.Bind: await frame.Apply<IndexBindPower>(target, amount); break;
            case BookEffect.Bleed: await frame.Apply<BleedPower>(target, amount); break;
            case BookEffect.Brittle: await frame.Apply<PageBrittlePower>(target, amount); break;
            case BookEffect.Burn: await frame.Apply<BurnPower>(target, amount); break;
            case BookEffect.Aroma: await frame.Apply<LibraryAromaPower>(target, amount); break;
            case BookEffect.Corrosion: await frame.Apply<CorrosionPower>(target, amount); break;
            case BookEffect.Dexterity: await frame.Apply<DirectiveDexterityPower>(target, amount); break;
            case BookEffect.Strength: await frame.Apply<DirectiveStrengthPower>(target, amount); break;
            case BookEffect.Guard: await frame.Apply<GuardPower>(target, amount); break;
            case BookEffect.Evade: await frame.Apply<PageEvasionPower>(target, amount); break;
            case BookEffect.Fragile: await frame.Apply<IndexFragilePower>(target, amount); break;
            case BookEffect.Paralyze: await frame.Apply<PageParalysisPower>(target, amount); break;
            case BookEffect.Mark: await frame.Apply<PageFocusPower>(target, amount); break;
            case BookEffect.Seal: await frame.Apply<PageSealPower>(target, amount); break;
            case BookEffect.Stagger: await frame.Apply<StaggerPower>(target, amount); break;
            case BookEffect.StatusImmunity:
                await frame.Apply<LibraryLongArmPower>(target, amount);
                foreach (var affliction in target.Powers.Where(LibraryLongArmPower.Affliction).ToArray())
                    await PowerCmd.Remove(affliction);
                break;
            case BookEffect.ClawEdge: await frame.Apply<LibraryClawEdgePower>(target, amount); break;
            case BookEffect.Frail: await frame.Apply<FrailPower>(target, amount); break;
            case BookEffect.Vulnerable: await frame.Apply<VulnerablePower>(target, amount); break;
            case BookEffect.Tempo: await frame.Apply<PageTempoPower>(target, amount); break;
            case BookEffect.Weak: await frame.Apply<WeakPower>(target, amount); break;
            case BookEffect.Immortal: await frame.Apply<LibraryImmortalPower>(target, amount); break;
            case BookEffect.Nail: await frame.Apply<LibraryNailPower>(target, amount); break;
            case BookEffect.Create:
                if (target.Player is { } recipient)
                    await LibraryPageTools.Grant(recipient, amount, frame.Source.IsUpgraded);
                break;
            case BookEffect.Gifts:
                for (int id = 1100023; id <= 1100027; id++)
                    await LibraryPageTools.Grant(frame.Player, id, frame.Source.IsUpgraded);
                break;
            case BookEffect.Baptism:
                await LibraryPageTools.Grant(frame.Player,
                    LibraryBookPower.Has(self, "WhiteNight_Red") ? 1100020 : 1100019, frame.Source.IsUpgraded);
                break;
            case BookEffect.Energy:
                if (target.Player is { } energized && target.IsAlive)
                    await PlayerCmd.GainEnergy(amount, energized);
                break;
            case BookEffect.MaxEnergy:
                if (target.Player is { PlayerCombatState: { } energy } full)
                    await PlayerCmd.GainEnergy(Math.Max(0, energy.MaxEnergy - energy.Energy), full);
                break;
            case BookEffect.Gold:
                if (target.Player is { } wealthy && target.IsAlive)
                    await PlayerCmd.GainGold(amount, wealthy);
                break;
            case BookEffect.Draw:
                if (target.Player is { } drawing) await CardPileCmd.Draw(frame.Choice, amount, drawing);
                break;
            case BookEffect.Heal:
                if (target.IsAlive) await CreatureCmd.Heal(target, amount);
                break;
            case BookEffect.HealPercent:
                await CreatureCmd.Heal(target, Math.Min(12, Math.Max(1, target.MaxHp * amount / 100)));
                break;
            case BookEffect.Block:
                await Block(target, amount);
                break;
            case BookEffect.Steady:
                await ReduceStagger(frame, target, amount * 3);
                await Block(target, amount);
                break;
            case BookEffect.RecoverStagger:
                await ReduceStagger(frame, target, amount);
                break;
            case BookEffect.Clean:
                await LibraryPageTools.Cleanse(target);
                break;
            case BookEffect.Pain:
            case BookEffect.Damage:
                await frame.Damage(target, amount);
                break;
            case BookEffect.Reflection:
                await frame.Damage(target, signal.Value * amount / 100);
                break;
            case BookEffect.SelfPercent:
            case BookEffect.Tear:
                await frame.Damage(target, Math.Min(60, Math.Max(1, target.CurrentHp * amount / 100)));
                break;
            case BookEffect.Fatal:
                if (!CombatManager.Instance.IsOverOrEnding) await CreatureCmd.Kill(target, frame.Source, force: true);
                break;
            case BookEffect.LifeSteal: await CreatureCmd.Heal(target, signal.Value * amount / 100); break;
            case BookEffect.StaggerPercent:
                await frame.Apply<StaggerPower>(target, LibraryPageTools.StaggerFraction(target, amount));
                break;
            case BookEffect.MaxDamage:
                await frame.Damage(target, Math.Min(amount == 10 ? 16 : 35, Math.Max(1, target.MaxHp * amount / 100)));
                break;
            case BookEffect.Stun:
                await LibraryPageTools.Stun(frame.Choice, self, target, frame.Source);
                break;
            case BookEffect.EndTurn:
                if (frame.Player.PlayerCombatState?.Phase == PlayerTurnPhase.Play)
                    PlayerCmd.EndTurn(frame.Player, false);
                break;
            case BookEffect.Permanent:
                await frame.Apply<StrengthPower>(target, amount);
                await frame.Apply<DexterityPower>(target, amount);
                break;
            case BookEffect.BattleMaxHp:
                var bonus = Math.Max(1, target.MaxHp * amount / 100);
                await frame.Apply<LibraryVitalityPower>(target, bonus);
                await CreatureCmd.GainMaxHp(target, bonus);
                break;
            case BookEffect.Focus:
                if (book.Focus?.IsAlive != true) book.Focus = target;
                break;
            case BookEffect.FocusRoll:
                book.Focus = target;
                break;
            case BookEffect.Threat:
                book.Threats[target] = book.Threats.GetValueOrDefault(target) + signal.Value;
                book.Focus = book.Threats.MaxBy(item => item.Value).Key;
                break;
            case BookEffect.Charm:
                book.Focus = target;
                await frame.Apply<PageFocusPower>(target, amount);
                break;
            case BookEffect.Plant:
                book.Focus = target;
                await frame.Apply<IndexBindPower>(target, amount);
                break;
            case BookEffect.Intruder:
                book.Focus = target;
                await frame.Apply<WeakPower>(target, amount);
                break;
            case BookEffect.WoundRally:
                await frame.Apply<DirectiveStrengthPower>(target, amount);
                break;
            case BookEffect.Retort:
                await frame.Apply<StaggerPower>(target, signal.Value * amount);
                break;
            case BookEffect.GuardRetort:
                await frame.Damage(target, Math.Max(1, signal.Value * amount / 100));
                break;
            case BookEffect.CounterThorn:
                await frame.Damage(target, amount);
                await frame.Apply<IndexBindPower>(target, 3);
                break;
            case BookEffect.LastFlame:
                await frame.Damage(target, amount);
                await frame.Apply<BurnPower>(target, 6);
                await frame.Damage(self, 10);
                break;
            case BookEffect.Malice:
                await frame.Damage(target, Math.Max(5, amount - self.CurrentHp * amount / self.MaxHp));
                break;
            case BookEffect.AlternateNail:
            case BookEffect.Hammer:
                if (target.GetPower<LibraryNailPower>() is { } nails)
                {
                    int damage = nails.Amount * amount;
                    await PowerCmd.Remove(nails);
                    await frame.Damage(target, damage);
                }
                else if (effect == BookEffect.AlternateNail)
                    await frame.Apply<LibraryNailPower>(target, 1);
                break;
            case BookEffect.Frost:
                if (await frame.Apply<LibraryFrostPower>(target, amount) is { Amount: >= 3 } frost)
                {
                    await PowerCmd.Remove(frost);
                    await LibraryPageTools.Stun(frame.Choice, self, target, frame.Source);
                }
                break;
            case BookEffect.Pleasure:
                if (await frame.Apply<LibraryPleasurePower>(target, amount) is { Amount: >= 3 } pleasure)
                {
                    await PowerCmd.Remove(pleasure);
                    await frame.Damage(target, 8);
                    await frame.Apply<StaggerPower>(target, 12);
                }
                break;
            case BookEffect.Cocoon:
                await frame.Apply<IndexBindPower>(target, amount);
                await frame.Apply<PageParalysisPower>(target, amount);
                await frame.Apply<IndexFragilePower>(target, amount);
                break;
            case BookEffect.Filth:
                await frame.Apply<IndexBindPower>(target, amount);
                await frame.Apply<PageParalysisPower>(target, amount);
                await frame.Apply<IndexFragilePower>(target, amount);
                await frame.Apply<BleedPower>(target, amount);
                break;
            case BookEffect.Nihil:
                await frame.Apply<IndexBindPower>(target, amount);
                await frame.Apply<WeakPower>(target, amount);
                await frame.Apply<PageBrittlePower>(target, amount);
                break;
            case BookEffect.Present:
                if (book.Focus?.IsAlive != true)
                {
                    book.Focus = target;
                    await frame.Apply<LibraryGiftPower>(target, amount);
                }
                break;
            case BookEffect.Expression:
                book.ExpressionCard = signal.Card;
                book.Expression = frame.Player.RunState.Rng.CombatCardGeneration.NextInt(-2, amount + 1);
                break;
            case BookEffect.Prank:
                book.ExpressionCard = signal.Card;
                bool win = frame.Player.RunState.Rng.CombatCardGeneration.NextInt(2) == 0;
                book.Expression = win ? amount : -2;
                if (!win) await frame.Damage(self, 4);
                break;
            case BookEffect.Matches:
                if (signal.Card == null) break;
                if (book.Marks.Count < amount) book.Marks.Add(signal.Card.Id);
                if (!book.Marks.Contains(signal.Card.Id)) break;
                book.Count++;
                if (book.Count >= 4 && frame.Player.RunState.Rng.CombatCardGeneration.NextInt(4) == 0)
                    await frame.Damage(self, 5);
                break;
            case BookEffect.Hug:
                if (book.ChainTarget != target)
                {
                    book.ChainTarget = target;
                    book.Count = 0;
                }
                int chance = Math.Min(95, 25 + book.Count++ * 10);
                if (frame.Player.RunState.Rng.CombatCardGeneration.NextInt(100) < chance)
                    await frame.Apply<StaggerPower>(target, amount);
                break;
            case BookEffect.Memory:
                book.Memory = Highest(frame.Hand, 1).FirstOrDefault()?.Id;
                break;
            case BookEffect.MemoryDiscount:
                if (signal.Card?.Id == book.Memory && frame.Player.PlayerCombatState is { } combat)
                    foreach (var same in combat.AllCards.Where(c => c.Id == book.Memory))
                    {
                        same.EnergyCost.AddThisCombat(-amount, reduceOnly: true);
                        same.InvokeEnergyCostChanged();
                    }
                break;
            case BookEffect.RandomCost:
                foreach (var card in frame.Hand.Where(c => !c.EnergyCost.CostsX && c.EnergyCost.Canonical is >= 0 and <= 3))
                {
                    card.EnergyCost.SetThisTurnOrUntilPlayed(frame.Player.RunState.Rng.CombatCardGeneration.NextInt(amount + 1), false);
                    card.InvokeEnergyCostChanged();
                }
                break;
            case BookEffect.ReshuffleHand:
                if (frame.Hand.Any()) await CardPileCmd.Add(frame.Hand.ToArray(), PileType.Draw, CardPilePosition.Random);
                await CardPileCmd.Draw(frame.Choice, amount, frame.Player);
                break;
            case BookEffect.DiscountHigh:
            case BookEffect.DiscountPair:
            case BookEffect.TimberHeart:
                foreach (var prize in Highest(frame.Hand, effect == BookEffect.DiscountHigh ? 1 : 2))
                    LibraryPageTools.Discount(prize, amount);
                break;
            case BookEffect.Friend:
                if (book.Friend != null && frame.Turn >= book.FriendTurn + amount)
                {
                    if (book.Friend.Pile != null && book.Friend.Pile.Type != PileType.Exhaust)
                        await CardCmd.Exhaust(frame.Choice, book.Friend);
                    book.Friend = null;
                    await frame.Damage(self, 5);
                }
                if (book.Friend == null)
                {
                    var hand = frame.Hand.ToArray();
                    if (hand.Length > 0) book.Friend = frame.Player.RunState.Rng.CombatCardGeneration.NextItem(hand);
                    book.FriendTurn = frame.Turn;
                }
                break;
            case BookEffect.FriendReward:
                if (signal.Card != null && signal.Card == book.Friend)
                {
                    book.Friend = null;
                    await PlayerCmd.GainEnergy(amount, frame.Player);
                    await Block(self, 8);
                }
                break;
            case BookEffect.Pebbles:
                book.MarkedCards.Clear();
                var pool = frame.Hand.ToList();
                while (pool.Count > 0 && book.MarkedCards.Count < amount)
                {
                    var card = frame.Player.RunState.Rng.CombatCardGeneration.NextItem(pool)!;
                    book.MarkedCards.Add(card);
                    pool.Remove(card);
                }
                break;
            case BookEffect.PebbleReward:
                if (signal.Card != null && book.MarkedCards.Remove(signal.Card))
                    await CreatureCmd.Heal(self, amount);
                else
                    await frame.Damage(self, 1);
                break;
            case BookEffect.FairyCare:
                await CreatureCmd.Heal(self, amount);
                book.Finished = ++book.Count >= 3;
                break;
            case BookEffect.FairyBite:
                book.Finished = true;
                await frame.Damage(self, amount);
                break;
            case BookEffect.HuntAllies:
                int wounds = 0;
                foreach (var ally in frame.Aura.Team.Where(e => e != self).ToArray())
                {
                    wounds += Math.Min(ally.CurrentHp, amount);
                    await frame.Damage(ally, amount);
                }
                await CreatureCmd.Heal(self, wounds == 0 ? amount : wounds);
                break;
            case BookEffect.Rhythm:
                await frame.Apply<DirectiveStrengthPower>(target, 1);
                await frame.Apply<StaggerPower>(target, amount);
                break;
            case BookEffect.Umbrella:
                await CreatureCmd.Heal(self, (signal.Value + 1) / 2);
                await frame.Apply<StaggerPower>(target, signal.Value * amount);
                break;
            case BookEffect.Nettle:
                await frame.Apply<GuardPower>(target, Math.Max(0, amount - book.Count++));
                break;
            case BookEffect.Petal:
                await CreatureCmd.Heal(self, amount);
                foreach (var enemy in frame.Aura.Enemies.ToArray())
                    await frame.Apply<StaggerPower>(enemy, 9);
                break;
            case BookEffect.Spring:
                foreach (var enemy in frame.Aura.Enemies.ToArray())
                    await frame.Apply<StaggerPower>(enemy, amount);
                await LibraryBookQueuePower.Queue(frame with { Target = self }, BookEffect.Evade, amount);
                break;
            case BookEffect.Reprise:
                await frame.Apply<LibraryReprisePower>(self, self.CurrentHp);
                await LibraryPageTools.Grant(frame.Player, amount, frame.Source.IsUpgraded);
                break;
            case BookEffect.Betray:
                await LibraryPageTools.Stun(frame.Choice, self, target, frame.Source);
                var other = frame.Aura.Pick(frame.Aura.Enemies.Where(enemy => enemy != target)).FirstOrDefault();
                await frame.Damage(other ?? target, amount);
                break;
            case BookEffect.Despair:
                foreach (var ally in frame.Aura.Team.ToArray())
                {
                    await LibraryBookQueuePower.Queue(frame with { Target = ally }, BookEffect.Strength, amount);
                    await LibraryBookQueuePower.Queue(frame with { Target = ally }, BookEffect.Tempo, 2);
                }
                foreach (var enemy in frame.Aura.Enemies.ToArray()) await frame.Apply<IndexFragilePower>(enemy, 2);
                break;
            case BookEffect.Greedy:
                await frame.Damage(target, amount);
                await CreatureCmd.Heal(self, 4);
                break;
            case BookEffect.GreedyRisk:
                if (!frame.Aura.HasNihil) await frame.Damage(self, amount);
                break;
            case BookEffect.Wrath:
                if (BookSignal.IsOrdinary(signal.Card))
                {
                    if (frame.Aura.Pick(frame.Aura.Enemies).FirstOrDefault() is { } randomFoe)
                        await frame.Damage(randomFoe, amount);
                }
                else if (signal.Card?.TargetType == TargetType.AnyEnemy)
                    book.OverrideTarget = frame.Aura.Pick(frame.Aura.Enemies).FirstOrDefault();
                await frame.Damage(self, amount);
                break;
            case BookEffect.CorrosionBind:
                await frame.Apply<IndexBindPower>(target, target.GetPowerAmount<CorrosionPower>() * amount);
                break;
            case BookEffect.Awaken:
                book.Awakened = true;
                break;
            case BookEffect.WolfClaw:
                await LibraryBookQueuePower.Queue(frame, BookEffect.Evade, amount);
                await LibraryBookQueuePower.Queue(frame, BookEffect.Strength, 3);
                await LibraryBookQueuePower.Queue(frame, BookEffect.ClawEdge, 2);
                break;
            case BookEffect.Corpse:
                book.Count++;
                await CreatureCmd.Heal(self, Math.Min(amount, Math.Max(1, self.MaxHp * amount / 100)));
                break;
            case BookEffect.CorpseStrength:
                await frame.Apply<DirectiveStrengthPower>(self, Math.Min(amount, book.Count));
                break;
            case BookEffect.Devour:
                var meals = frame.Hand.Take(amount).ToArray();
                foreach (var meal in meals) await CardCmd.Exhaust(frame.Choice, meal);
                book.Count = meals.Length;
                await frame.Apply<StrengthPower>(self, book.Count);
                break;
            case BookEffect.DevourGuard: await frame.Apply<GuardPower>(self, amount * book.Count); break;
            case BookEffect.DevourEnergy:
                if (book.Count >= amount) await PlayerCmd.GainEnergy(1, frame.Player);
                break;
            case BookEffect.Wisdom:
                var held = frame.Hand.ToArray();
                if (held.Length > 0)
                {
                    await CardCmd.Discard(frame.Choice, frame.Player.RunState.Rng.CombatCardGeneration.NextItem(held)!);
                    await PlayerCmd.GainEnergy(amount, frame.Player);
                }
                break;
            case BookEffect.Harvest:
                if (target.CurrentHp - target.GetPowerAmount<StaggerPower>() > self.CurrentHp - self.GetPowerAmount<StaggerPower>()
                    || (BookSignal.IsOrdinary(signal.Card) && self.Block > 0))
                {
                    await frame.Apply<StaggerPower>(target, amount);
                    await ReduceStagger(frame, self, 10);
                }
                break;
            case BookEffect.CopyIntent:
                for (int i = 0; i < amount; i++)
                    await LibraryPageTools.Grant(frame.Player, 1100001, frame.Source.IsUpgraded, free: true);
                break;
            case BookEffect.Courage:
                int team = frame.Aura.Team.Count(e => e != self);
                if (team == 0)
                {
                    await frame.Apply<DirectiveStrengthPower>(self, 1);
                    await frame.Apply<GuardPower>(self, 1);
                }
                else
                {
                    await frame.Apply<DirectiveStrengthPower>(self, amount * team);
                    await frame.Apply<GuardPower>(self, amount * team);
                }
                break;
            case BookEffect.Route:
                book.Route.Clear();
                book.Route.AddRange(frame.Aura.Enemies.OrderBy(e => e.CurrentHp));
                book.RouteIndex = 0;
                break;
            case BookEffect.FollowRoute:
                if (book.Route.Count > book.RouteIndex && book.Route[book.RouteIndex] == target)
                    book.RouteIndex = (book.RouteIndex + 1) % book.Route.Count;
                if (book.Route.Count > 0)
                {
                    var next = book.Route.Skip(book.RouteIndex).Concat(book.Route.Take(book.RouteIndex))
                        .FirstOrDefault(c => c.IsAlive && c.IsHittable);
                    book.Route.RemoveAll(c => c.IsDead || !c.IsHittable);
                    book.RouteIndex = next == null ? 0 : book.Route.IndexOf(next);
                }
                break;
            case BookEffect.Watching:
                await PlayerCmd.GainEnergy(amount, frame.Player);
                if (frame.Aura.Pick(frame.Aura.Team.Where(e => e != self)).FirstOrDefault()?.Player is { } teammate)
                    await PlayerCmd.LoseEnergy(1, teammate);
                break;
            case BookEffect.Lantern:
                await frame.Apply<PageFocusPower>(target, amount);
                await frame.Apply<GuardPower>(self, amount);
                break;
            case BookEffect.UnhurtGain: book.Count += amount; break;
            case BookEffect.UnhurtReset: book.Count = 0; break;
            case BookEffect.Atonement:
                var staggered = frame.Aura.Enemies.Where(LibraryBookPower.Impaired).ToArray();
                if (staggered.Length == 0) break;
                foreach (var enemy in staggered) await frame.Damage(enemy, amount);
                foreach (var ally in frame.Aura.Team.ToArray()) await frame.Apply<DirectiveStrengthPower>(ally, 2);
                break;
        }
    }

    private static Task<decimal> Block(Creature creature, int amount)
        => CreatureCmd.GainBlock(creature, amount, ValueProp.Unpowered, null, fast: true);

    private static Task ReduceStagger(BookFrame frame, Creature target, int amount)
        => target.GetPower<StaggerPower>() is { } stagger
            ? PowerCmd.ModifyAmount(frame.Choice, stagger, -Math.Min(amount, stagger.Amount), frame.Self, frame.Source)
            : Task.CompletedTask;

    private static IEnumerable<CardModel> Highest(IEnumerable<CardModel> hand, int count)
        => hand.Where(card => !card.EnergyCost.CostsX && card.EnergyCost.Canonical >= 0 &&
                card.Type is CardType.Attack or CardType.Skill or CardType.Power)
            .OrderByDescending(card => card.EnergyCost.Canonical).Take(count).ToArray();
}
