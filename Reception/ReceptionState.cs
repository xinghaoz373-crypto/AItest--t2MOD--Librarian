using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Random;
using T2Mod.Cards;
using T2Mod.Powers;

namespace T2Mod.Reception;

internal sealed class ReceptionState(EmotionFloorPower rules)
{
    // 每场从零开始。每次跨级都锁定当时的累计情感，多段攻击连续升级也只使用各自门槛前的硬币。
    internal static readonly int[] Threshold = [0, 2, 4, 6, 9, 12];
    internal static int LevelAt(int coins) => Array.FindLastIndex(Threshold, n => n <= Math.Max(0, coins));
    private readonly List<ShelfPage> _chosen = [];
    private readonly List<ShelfPage> _egos = [];
    private readonly List<bool> _coins = [];
    internal IReadOnlyList<ShelfPage> Chosen => _chosen;
    internal IReadOnlyList<ShelfPage> Egos => _egos;
    internal Player Player => rules.Owner.Player!;
    internal LibraryFloor Floor => FloorSelection.For(Player);
    internal int Coins => _coins.Count;
    internal int Level => LevelAt(Coins);
    internal int Positive => _coins.Count(c => c);
    internal int Negative => Coins - Positive;
    internal int Next => _chosen.Count + 1;
    internal int NextEgo => _egos.Count + 3;
    internal int Unclaimed => Math.Max(0, Level - _chosen.Count);
    internal int EgoChoices => Math.Max(0, Level - NextEgo + 1);
    internal bool CanUseEgo => EgoChoices > 0 && NextEgo < Next;
    internal bool CanAct => rules.Owner.IsAlive && !CombatManager.Instance.IsOverOrEnding &&
        Player.PlayerCombatState?.Phase == PlayerTurnPhase.Play &&
        rules.Owner.GetPower<EmotionFloorPower>() == rules;
    internal bool PromptPending => Unclaimed > 0 || CanUseEgo;
    internal event Action? Changed;
    internal void Refresh() => Changed?.Invoke();

    internal void Coin(bool positive)
    {
        if (Level == 5) return;
        _coins.Add(positive);
        Changed?.Invoke();
    }

    internal void RestoreCoins(int total)
    {
        while (Coins < Math.Min(Threshold[^1], total)) Coin(true);
    }

    internal bool IsPositive(int index) => _coins[index];
    internal int Reds(int level) => _coins.Take(Threshold[level]).Count(p => !p);
    internal int Earned(int level) => Math.Min(Coins, Threshold[level]);
    internal static int Tier(int level) => level switch { 1 or 2 => 1, 3 or 4 => 2, 5 => 3, _ => -1 };
    internal bool Has(ShelfPage page) => page.Ego ? _egos.Contains(page) : _chosen.Contains(page);
    internal string Progress => $"{Floor.Name} · 情感等级 {Level} · 异想体待选 {Unclaimed} 张 · E.G.O 待选 {EgoChoices} 张";
    internal string History => "已选 " + string.Join("、", _chosen.Concat(_egos).Select(page => page.Card.Title));
    internal string EmotionText => $"情感等级 {Level}　累计正面 {Positive} 枚，负面 {Negative} 枚。" +
        (Level == 5 ? "等级已满，后续硬币仍可为 E.G.O 回充。" : $"再获 {Threshold[Level+1] - Coins} 枚升级。");

    // 原作完全解放楼层的选页规则。用整个接待的硬币计算倾向，先按距离分组，只在末组等概率无放回抽取。
    internal static int Center(int level, int positive, int negative)
    {
        int total = positive + negative;
        float balance = total == 0 ? .5f : (positive - negative) / (float)total;
        float adjusted = balance / ((11f - level) / 10f);
        return Math.Abs(adjusted) < .1 ? 0 : Math.Sign(adjusted) * (Math.Abs(adjusted) < .3 ? 1 : 2);
    }

    internal int CenterAt(int level) => Center(level, Earned(level) - Reds(level), Reds(level));

    internal ShelfPage[] Offer()
    {
        if (!PromptPending || !FloorSelection.Known(Player)) return [];
        var floor = Floor;
        int level = CanUseEgo ? 0 : Next;
        bool ego = level == 0;
        int step = ego ? NextEgo : level;
        int tier = ego ? 0 : Tier(level);
        int center = ego ? 0 : CenterAt(level);
        ulong salt = (ulong)Player.RunState.TotalFloor * 256 + (ulong)floor.Index * 16 +
            (ulong)step + (ego ? 8UL : 0UL);
        var rng = new Rng(Player, rules.Id, salt);
        var groups = floor.Pages.Where(p => p.Tier == tier && !Has(p))
            .GroupBy(p => Math.Abs(p.Rate - center)).OrderBy(g => g.Key);
        const int count = 3;
        var result = new List<ShelfPage>(count);
        foreach (var group in groups)
        {
            var tied = group.ToList();
            if (result.Count + tied.Count <= count) result.AddRange(tied);
            else while (result.Count < count)
            {
                int i = rng.NextInt(tied.Count);
                result.Add(tied[i]);
                tied.RemoveAt(i);
            }
            if (result.Count == count) break;
        }
        return result.ToArray();
    }

    internal bool CanChoose(LibraryFloor floor, ShelfPage page, int level)
    {
        if (Floor != floor || Has(page) || !floor.Pages.Contains(page) ||
            (page.Ego ? level != NextEgo || !CanUseEgo : level != Next || level > Level || CanUseEgo)) return false;
        return Offer().Contains(page);
    }

    internal async Task Choose(PlayerChoiceContext ctx, int index, int pageIndex, int level)
    {
        if (!CanAct || (uint)index >= ReceptionCatalog.Floors.Length) return;
        var floor = ReceptionCatalog.Floors[index];
        if ((uint)pageIndex >= floor.Pages.Length) return;
        var page = floor.Pages[pageIndex];
        if (!CanChoose(floor, page, level)) return;

        if (!page.Ego)
        {
            // 仅保留能力来源模型。没有进入牌堆、抽牌或打出能力牌的副作用。
            var book = (AbnormalityBook)page.Card.ToMutable();
            book.Owner = Player;
            await book.Activate(ctx);
            _chosen.Add(page);
        }
        else
        {
            var card = rules.Owner.CombatState!.CreateCard(page.Card, Player);
            if (page.FirstCost < page.Cost)
                card.EnergyCost.SetUntilPlayed(page.FirstCost, reduceOnly: true);
            var pile = Player.PlayerCombatState!.Hand.Cards.Count < CardPile.MaxCardsInHand
                ? PileType.Hand : PileType.Draw;
            var result = await CardPileCmd.AddGeneratedCardToCombat(card, pile, Player, CardPilePosition.Top);
            if (!result.success) return;
            _egos.Add(page);
            CardCmd.PreviewCardPileAdd(result);
        }
        Changed?.Invoke();
    }
}
