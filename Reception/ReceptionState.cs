using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Random;
using T2Mod.Cards;
using T2Mod.Characters;
using T2Mod.Powers;

namespace T2Mod.Reception;

/// <summary>每个司书各有一份接待记录，和常驻规则一起随战斗销毁。预览不改变对局随机数。</summary>
internal sealed class ReceptionState(LibrarianCombatRulesPower rules)
{
    private readonly int[] _negative = new int[5];
    private readonly List<ShelfPage> _borrowed = [];
    internal IReadOnlyList<ShelfPage> Borrowed => _borrowed;
    internal FloorTrials Trials { get; } = new();
    internal Player Player => rules.Owner.Player!;
    internal LibraryFloor? Floor { get; private set; }
    internal ShelfPage? Ego { get; private set; }
    internal bool BookmarkUsed { get; private set; }
    internal int Coins { get; private set; }
    internal int PendingRed { get; private set; }
    internal int Level => Coins / 4;
    internal int Next => _borrowed.Count + 1;
    internal int Unclaimed => Math.Max(0, Level - _borrowed.Count);
    internal bool CanUseEgo => Level >= 3 && Ego == null;
    internal bool CanAct => rules.Owner.IsAlive && !CombatManager.Instance.IsOverOrEnding &&
        Player.PlayerCombatState?.Phase == PlayerTurnPhase.Play &&
        rules.Owner.GetPower<LibrarianCombatRulesPower>() == rules;

    internal event Action? Changed;

    // 每次真实受创染红接下来的两枚硬币，不凭空多发硬币，不重复触发原有的升级被动。
    internal void Hurt()
    {
        PendingRed = Math.Min(PendingRed + 2, Math.Min(4, 20 - Coins));
        Changed?.Invoke();
    }

    internal void UpdateCoins(int total)
    {
        int count = Math.Clamp(total, 0, 20);
        if (count <= Coins) return;
        for (; Coins < count; Coins++)
        {
            if (PendingRed <= 0) continue;
            _negative[Coins / 4]++;
            PendingRed--;
        }
        Changed?.Invoke();
    }

    internal int Reds(int level) => _negative[level - 1];
    internal int Earned(int level) => Math.Clamp(Coins - 4 * (level - 1), 0, 4);
    internal static int Tier(int level) => level switch { 1 or 2 => 1, 3 or 4 => 2, 5 => 3, _ => -1 };
    internal bool Has(ShelfPage page) => page == Ego || _borrowed.Contains(page);
    internal bool Active(ShelfPage page) => page.Card switch
    {
        JudgementBook => rules.Owner.HasPower<JudgementBookPower>(),
        BloodObsessionBook => rules.Owner.HasPower<BloodObsessionBookPower>(),
        SeventhBulletBook => rules.Owner.HasPower<SeventhBulletBookPower>(),
        _ => !page.Ego && LibraryBookPower.Has(rules.Owner, page.Key),
    };

    internal string Progress => $"{Floor?.Name ?? "未选楼层"} · 情感 {Level} 级 · 可借异想体 {Unclaimed} 张" +
        (CanUseEgo ? " · E.G.O 可借" : "");
    internal string History => "已借 " + string.Join("、", _borrowed.Select(page => page.Card.Title)
        .Concat(Ego == null ? [] : new[] { Ego.Card.Title }));
    internal string EmotionText
    {
        get
        {
            int level = Math.Min(5, Level + 1);
            string red = PendingRed == 0 ? "" : $"接下来 {PendingRed} 枚为负面。";
            return $"第 {level} 级这组硬币中，正面 {Earned(level) - Reds(level)}，负面 {Reds(level)}。{red}";
        }
    }

    internal ShelfPage[] Offer(LibraryFloor floor, int level)
    {
        if (level is < 0 or > 5) return [];
        // 独立种子固定到地图层、司书、楼层与情感等级。关窗、切层、搜索都不会刷新候选。
        ulong salt = (ulong)Player.RunState.TotalFloor * 256 + (ulong)floor.Index * 8 + (ulong)level;
        var rng = new Rng(Player, rules.Id, salt);
        int tier = level == 0 ? 0 : Tier(level);
        // E.G.O 每场只能借一次，选中后仍在原位标出已借，方便复查效果。
        var pool = floor.Pages.Where(page => page.Tier == tier && (level == 0 || !Has(page)))
            .OrderBy(_ => rng.NextInt()).ToList();
        if (level == 0)
        {
            int count = Trials.For(floor).Complete && Level >= 3 ? 5 : Math.Clamp(Level, 3, 5);
            return pool.Take(count).ToArray();
        }
        if (pool.Count <= 3) return pool.ToArray();

        // 负面至少两枚时，优先给两个崩坏位。组合楼层保证至少展示一张当前阶位未借的组件。
        bool breakdown = Reds(level) >= 2;
        var route = floor.Theme.Route;
        var component = pool.FirstOrDefault(page => route.Contains(page.Key) && !Active(page));
        var result = new List<ShelfPage>(3);
        if (component != null) result.Add(component);
        foreach (bool negative in new[] { breakdown, !breakdown })
        {
            int needed = (negative == breakdown ? 2 : 1) - result.Count(p => p.Breakdown == negative);
            result.AddRange(pool.Where(p => p.Breakdown == negative && p != component).Take(needed));
        }
        return result.Concat(pool).Distinct().Take(3).ToArray();
    }

    // 两处入口共用判定。动作真正执行时还要复核楼层、名额、阶位、书签与具体页，防止连点或延迟包重复发牌。
    internal bool CanBorrow(LibraryFloor floor, ShelfPage page, int level, bool bookmark)
    {
        if (Player.Character is not (LibrarianFactionBase or LibrarianCharacter) ||
            Floor != null && Floor != floor || !floor.Pages.Contains(page) || Has(page)) return false;
        if (page.Ego)
            return level == 0 && CanUseEgo && !bookmark && Offer(floor, 0).Contains(page);
        if (level != Next || level > Level || page.Tier != Tier(level)) return false;
        bool offered = Offer(floor, level).Contains(page);
        return bookmark ? !offered && !BookmarkUsed : offered;
    }

    internal async Task Borrow(int floorIndex, int pageIndex, int level, bool bookmark)
    {
        if (!CanAct || (uint)floorIndex >= ReceptionCatalog.Floors.Length) return;
        var floor = ReceptionCatalog.Floors[floorIndex];
        if ((uint)pageIndex >= floor.Pages.Length) return;
        var page = floor.Pages[pageIndex];
        if (!CanBorrow(floor, page, level, bookmark)) return;

        var card = rules.Owner.CombatState!.CreateCard(page.Card, Player);
        if (page.FirstCost < page.Cost)
            card.EnergyCost.SetUntilPlayed(page.FirstCost, reduceOnly: true);
        var pile = Player.PlayerCombatState!.Hand.Cards.Count < CardPile.MaxCardsInHand
            ? PileType.Hand : PileType.Draw;
        var result = await CardPileCmd.AddGeneratedCardToCombat(card, pile, Player, CardPilePosition.Top);
        if (!result.success) return;

        Floor = floor;
        if (page.Ego) Ego = page;
        else _borrowed.Add(page);
        BookmarkUsed |= bookmark;
        Changed?.Invoke();
        CardCmd.PreviewCardPileAdd(result);
    }
}
