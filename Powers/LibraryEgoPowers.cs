using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using T2Mod.Cards;

namespace T2Mod.Powers;

public sealed class LibrarySynchronizationPower : PageStatusPower
{
    private static readonly int[] BulletPages = [920001, 920002, 920003, 920004, 920005];
    private static readonly int[] HoodPages = [920101, 920102, 920103, 920104, 920105];
    private static readonly int[][] ApostlePages =
    [
        [920201, 920202, 920203, 920204, 920301, 920302, 920303, 920401],
        [920201, 920202, 920203, 920402, 920403, 920501, 920502, 920503],
        [920201, 920202, 920203, 920204, 920601, 920602, 920603],
    ];

    private bool _upgraded;
    private bool _desynchronize;
    private int _scene;
    internal int Form { get; private set; }

    protected override string TitleText => "E.G.O 同化";
    protected override string DescriptionText => "同化还有 {Amount} 幕。每幕获得对应的同化招式。";
    protected override string T2IconPath => "res://mod/eff_aegis.ctex";
    internal override string LiveDetails
    {
        get
        {
            string form = Form switch { 1 => "魔弹射手", 2 => "小红帽雇佣兵", 3 => "白夜", _ => "等待同化" };
            if (_desynchronize || Amount <= 1)
                return $"当前形态：{form}。下回合开始解除同化，并移除未用的同化招式。";
            return $"当前形态：{form}。下回合发放：" +
                   string.Join("、", PagesForScene().Select(PageRuleText.ReferenceName)) +
                   (Form == 3 ? "。白夜每幕还为所有存活友方各给予 5 守护。" : "。");
        }
    }

    internal static async Task Start(PagePlay play, int form)
    {
        if (play.Self.GetPower<LibrarySynchronizationPower>() is { } old)
            await old.Finish();
        var sync = await PageCombat.Apply<LibrarySynchronizationPower>(play, play.Self, 3);
        if (sync == null)
            return;
        sync.Form = form;
        sync._upgraded = play.Card.IsUpgraded;
        await sync.Deal(play.Player, play.Choice);
    }

    internal void Desynchronize() => _desynchronize = true;

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext ctx, Player player)
    {
        if (player.Creature != Owner)
            return;
        if (_desynchronize || Amount <= 1)
        {
            await Finish();
            return;
        }
        await PowerCmd.Decrement(this);
        await Deal(player, ctx);
    }

    private async Task Deal(Player player, PlayerChoiceContext ctx)
    {
        int[] pages = PagesForScene();
        _scene++;
        foreach (int id in pages)
            await LibraryPageTools.Grant(player, id, _upgraded);
        if (Form != 3)
            return;
        var allies = Owner.CombatState?.GetTeammatesOf(Owner).Where(ally => ally.IsAlive).ToArray() ?? [Owner];
        foreach (var ally in allies)
            await PowerCmd.Apply<GuardPower>(ctx, ally, 5, Owner, null);
    }

    private int[] PagesForScene() => Form switch
    {
        1 => BulletPages,
        2 => HoodPages,
        3 => ApostlePages[Math.Min(_scene, ApostlePages.Length - 1)],
        _ => [],
    };

    private async Task Finish()
    {
        var player = Owner.Player;
        var temporary = player?.PlayerCombatState?.AllCards.OfType<LorPage>()
            .Where(card => card.SourceId is >= 920001 and <= 920603 &&
                           card.Pile?.Type is PileType.Hand or PileType.Draw or PileType.Discard).ToArray() ?? [];
        if (temporary.Length > 0) await CardPileCmd.RemoveFromCombat(temporary);
        await PowerCmd.Remove(this);
    }
}

public sealed class LibraryEgoRechargePower : PageStatusPower
{
    internal const int NeededCoins = 10;
    private Dictionary<CardModel, int> _spent = [];
    protected override string TitleText => "E.G.O 充能";
    protected override string DescriptionText => $"E.G.O 消耗后需收集 {NeededCoins} 枚新的情感硬币，之后回到弃牌堆。";
    protected override string T2IconPath => "res://mod/eff_charge.ctex";
    internal override string LiveDetails => string.Join("\n", _spent.Select(pair =>
        $"「{pair.Key.Title}」 · 尚需 {pair.Value}/{NeededCoins} 枚"));

    protected override void DeepCloneFields()
    {
        base.DeepCloneFields();
        _spent = [];
    }

    internal static async Task Register(PlayerChoiceContext ctx, CardModel card)
    {
        var owner = card.Owner.Creature;
        if (!owner.IsAlive || CombatManager.Instance.IsOverOrEnding)
            return;
        if (card is LorPage page && page.SourceId is >= 9910011 and <= 9910019)
            await LibraryAngelaPower.Add(ctx, page);
        if (owner.GetPower<LibraryEgoRechargePower>()?._spent.ContainsKey(card) == true)
            return;
        var power = await PowerCmd.Apply<LibraryEgoRechargePower>(ctx, owner, 1, owner, card, silent: true);
        if (power != null) power._spent[card] = NeededCoins;
    }

    internal static Task Earn(PlayerChoiceContext ctx, CardModel source, int count) =>
        Earn(ctx, source.Owner.Creature, source, count);

    internal static async Task Earn(PlayerChoiceContext ctx, Creature owner, CardModel? source, int count)
    {
        if (owner.GetPower<LibraryEgoRechargePower>() is not { } power)
            return;
        foreach (var (card, coins) in power._spent.ToArray())
        {
            if (card == source)
                continue;
            int remaining = coins - count;
            if (remaining > 0 || card.Pile?.Type != PileType.Exhaust)
            {
                power._spent[card] = Math.Max(0, remaining);
                continue;
            }
            power._spent.Remove(card);
            CardCmd.PreviewCardPileAdd(await CardPileCmd.Add(card, PileType.Discard));
        }
        if (power._spent.Count == 0)
            await PowerCmd.Remove(power);
        else if (power._spent.Count != power.Amount)
            await PowerCmd.ModifyAmount(ctx, power, power._spent.Count - power.Amount, owner, source, silent: true);
    }
}

public sealed class LibraryAngelaPower : PageStatusPower
{
    private HashSet<int> _used = [];
    protected override string TitleText => "浮光";
    protected override string DescriptionText => "集齐安吉拉的九张不同 E.G.O 后，获得她最后的书页。";
    protected override string T2IconPath => "res://mod/eff_aegis.ctex";
    internal override string LiveDetails => $"已用 {_used.Count}/9。" + (_used.Count == 9 ? "最后的书页已发放。" :
        "\n尚需：" + string.Join("、", Enumerable.Range(9910011, 9).Where(id => !_used.Contains(id))
            .Select(PageRuleText.ReferenceName)));
    protected override void DeepCloneFields()
    {
        base.DeepCloneFields();
        _used = [];
    }

    internal static async Task Add(PlayerChoiceContext ctx, LorPage page)
    {
        var owner = page.Owner.Creature;
        if (owner.GetPower<LibraryAngelaPower>()?._used.Contains(page.SourceId) == true)
            return;
        var power = await PowerCmd.Apply<LibraryAngelaPower>(ctx, owner, 1, owner, page, silent: true);
        if (power != null && power._used.Add(page.SourceId) && power._used.Count == 9)
            await LibraryPageTools.Grant(page.Owner, 9910020, page.IsUpgraded);
    }
}

public sealed class LibraryBleedLockPower : PageTurnPower
{
    protected override string TitleText => "血欲";
    protected override string DescriptionText => "本回合流血触发后保留层数。";
    protected override string T2IconPath => "res://mod/eff_bleed.ctex";
}

public sealed class LibrarySuppressedPower : PageTurnPower
{
    protected override string TitleText => "目灯";
    protected override string DescriptionText => "本回合的攻击忽略自身的力量修正。";
    protected override string T2IconPath => "res://mod/eff_strength.ctex";
    public override decimal ModifyDamageAdditive(Creature? target, decimal amount, ValueProp props,
        Creature? dealer, CardModel? source, CardPlay? play)
        => dealer == Owner && props.IsPoweredAttack() ? -Owner.GetPowerAmount<StrengthPower>() : 0;
}

public sealed class LibraryHandTaxPower : PageTurnPower
{
    protected override string TitleText => "提线";
    protected override string DescriptionText => "这名角色本回合的攻击和技能费用提高 {Amount}。";
    protected override string T2IconPath => "res://mod/eff_aegis.ctex";

    public override bool TryModifyEnergyCostInCombat(CardModel card, decimal originalCost, out decimal modifiedCost)
    {
        bool applies = card.Owner.Creature == Owner && card.Type is CardType.Attack or CardType.Skill;
        modifiedCost = originalCost + (applies ? Amount : 0);
        return applies;
    }
}

public sealed class LibraryRestoreNextPower : PageStatusPower
{
    protected override string TitleText => "返始";
    protected override string DescriptionText => "下回合恢复至记录的 {Amount} 生命，清除混乱并补满能量。";
    protected override string T2IconPath => "res://mod/eff_aegis.ctex";
    public override async Task AfterPlayerTurnStart(PlayerChoiceContext ctx, Player player)
    {
        if (player.Creature != Owner || !Owner.IsAlive)
            return;
        int hp = Math.Min(Owner.MaxHp, Math.Max(1, Amount));
        await CreatureCmd.SetCurrentHp(Owner, hp);
        if (Owner.GetPower<StaggerPower>() is { } stagger) await PowerCmd.Remove(stagger);
        if (player.PlayerCombatState is { } energy)
            await PlayerCmd.GainEnergy(Math.Max(0, energy.MaxEnergy - energy.Energy), player);
        await PowerCmd.Remove(this);
    }
}

public sealed class LibraryVoidPower : PageStatusPower
{
    protected override string TitleText => "万物归虚";
    protected override string DescriptionText => "每回合获得 {Amount} 临时力量与敏捷。";
    protected override string T2IconPath => "res://mod/eff_corrosion.ctex";
    public override async Task AfterPlayerTurnStart(PlayerChoiceContext ctx, Player player)
    {
        if (player.Creature != Owner)
            return;
        await PowerCmd.Apply<DirectiveStrengthPower>(ctx, Owner, Amount, Owner, null);
        await PowerCmd.Apply<DirectiveDexterityPower>(ctx, Owner, Amount, Owner, null);
    }
}

public sealed class LibraryEmeraldPower : PageTurnPower
{
    protected override string TitleText => "翡翠";
    protected override string DescriptionText => "书页命中会为攻击者恢复 1 能量，还可触发 {Amount} 次。";
    protected override string T2IconPath => "res://mod/eff_aegis.ctex";
    public override async Task AfterDamageReceived(PlayerChoiceContext ctx, Creature target, DamageResult result,
        ValueProp props, Creature? dealer, CardModel? cardSource)
    {
        if (result.Receiver != Owner || dealer?.Player is not { } player || !props.IsPoweredAttack() ||
            result.UnblockedDamage <= 0)
            return;
        await PlayerCmd.GainEnergy(1, player);
        await PowerCmd.Decrement(this);
    }
}
