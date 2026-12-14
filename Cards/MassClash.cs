using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using T2Mod.Powers;

namespace T2Mod.Cards;

internal static class MassClash
{
    // 只读取目前的意图和状态。不能在悬停时调用 ApplyRules，那里会发牌、扣血、消耗充能或推进随机数。
    internal static string? Preview(CardModel card, Creature self)
    {
        if (card is not (LorPage { UsesMassClash: true } or Page910001 or Page910005) ||
            self.CombatState == null || self.IsDead) return null;
        var foes = self.CombatState.HittableEnemies
            .Select(foe => (Foe: foe, Intent: PageCombat.ReadIntent(self, foe))).ToArray();
        if (foes.Length == 0) return null;
        var focus = foes.MaxBy(row => row.Intent.Total).Foe;
        bool sum = card is LorPage { Style: PageStyle.Summation } or Page910001;
        var lines = new List<string>
        {
            sum ? "清算 · 超过总门槛才命中并尝试中断。" : "交锋 · 每段须超过单段门槛。"
        };
        for (int i = 0; i < foes.Length; i++)
        {
            var (foe, intent) = foes[i];
            int threshold = sum ? intent.Total : intent.Single;
            int[] scores = card is LorPage page ? page.PreviewScores(self, foe, foe == focus)
                : [((ColorlessEgoAttack)card).ContestScore(self, foe)];
            int won = scores.Count(score => score > threshold);
            string outcome = won == 0 ? "未过" : scores.Length > 1 ? $"过 {won}/{scores.Length}" :
                card is Page910005 ? "过 3 段" : "通过";
            lines.Add($"{i + 1}. {foe.Name}　{string.Join("、", scores)} 对 {threshold} · {outcome}");
        }
        lines.Add("按当前状态预计，出牌中途的变化另计。");
        return string.Join("\n", lines);
    }
}

public abstract partial class LorPage
{
    private int SummationScore(Creature self, Creature enemy, int bonus)
    {
        int score = KeyPageStatusPower.MassBoost(self, enemy, this);
        int modifier = bonus + PageCombat.Speed(self) - 3;
        for (int i = 0; i < _dice.Length; i++)
            if (_dice[i].IsAttack && !_dice[i].Counter)
                score += DieAmount(i) + modifier;
        return score;
    }

    private int IndividualScore(Creature self, Creature enemy, BookSignal signal, int value, int pressure,
        int initialStrength = 0) =>
        value + pressure + PageCombat.Speed(self) - 3 +
        LibraryBookPower.Dice(self, BookMoment.ClashScore, signal) +
        KeyPageStatusPower.MassBoost(self, enemy, this) +
        (Has(PageSetting.Unmodified) ? 0 : self.GetPowerAmount<StrengthPower>() + initialStrength);

    // 当前群攻页中影响起始威力的条件仅有低生命与主目标。后续触发不提前执行。
    internal int[] PreviewScores(Creature self, Creature enemy, bool focus)
    {
        bool Applies(PageRule rule) => rule.Condition switch
        {
            PageCondition.Always => true,
            PageCondition.Focused => focus,
            PageCondition.LowHealth => self.CurrentHp * 100L <= self.MaxHp * (long)rule.Threshold,
            _ => false,
        };

        var initial = _rules.Where(r => r.Timing is PageTiming.Start or PageTiming.Use && r.Delay == 0 && Applies(r));
        int bonus = initial.Where(r => r.Action == PageAction.PageBonus).Sum(r => r.Amount);
        if (Style == PageStyle.Summation) return [SummationScore(self, enemy, bonus)];

        int strength = initial.Where(r => r.Action == PageAction.TempStrength && r.Recipient == PageRecipient.Self)
            .Sum(r => r.Amount);
        var scores = new List<int>();
        int last = Array.FindLastIndex(_dice, d => d.IsAttack && !d.Counter);
        for (int i = 0; i <= last; i++)
        {
            var die = _dice[i];
            if (die.Counter || !die.IsAttack) continue;
            var signal = new BookSignal(enemy, this, 0, ValueProp.Move, die.Kind, i == last);
            int dieBonus = die.Rules.Where(r => r is { Timing: PageTiming.Roll, Action: PageAction.DieBonus } && Applies(r))
                .Sum(r => r.Amount);
            int value = DieAmount(i) + bonus + dieBonus + PageCombat.KindBonus(self, die.Kind) +
                LibraryBookPower.Dice(self, BookMoment.Offense, signal);
            scores.Add(IndividualScore(self, enemy, signal, Math.Max(0, value), 0, strength));
        }
        return scores.ToArray();
    }
}
