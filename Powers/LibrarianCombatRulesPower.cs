using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using T2Mod.Cards;
using T2Mod.Reception;
using T2Mod.Relics;

namespace T2Mod.Powers;

public sealed class LibrarianCombatRulesPower : PageStatusPower
{
    protected override string TitleText => "司书常驻规则";
    protected override string DescriptionText => "点击查看楼层接待。每级可借一张异想体书页，3 级起另可借一张 E.G.O。首次借阅确定本场楼层。";
    protected override string T2IconPath => "res://mod/relic_directive.ctex";
    public override bool ShouldPlayVfx => false;
    private ReceptionState? _reception;
    internal ReceptionState Reception => _reception ??= new(this);

    protected override void DeepCloneFields()
    {
        base.DeepCloneFields();
        _reception = null;
    }

    public override Task AfterPowerAmountChanged(PlayerChoiceContext ctx, PowerModel power, decimal amount,
        Creature? applier, CardModel? source)
    {
        if (power.Owner == Owner && power is PageEmotionPower && amount > 0)
            Reception.UpdateCoins(power.Amount);
        else if (power.Owner.Side != Owner.Side && applier == Owner && amount > 0)
            Reception.Trials.Inflicted(power, (int)amount);
        return Task.CompletedTask;
    }

    public override Task AfterCardPlayed(PlayerChoiceContext ctx, CardPlay play)
    {
        if (play.Player.Creature == Owner) Reception.Trials.Played(play.Card);
        return Task.CompletedTask;
    }

    public override Task AfterCardDrawn(PlayerChoiceContext ctx, CardModel card, bool fromHandDraw)
    {
        if (card.Owner.Creature == Owner && !fromHandDraw) Reception.Trials.Drew();
        return Task.CompletedTask;
    }

    public override Task AfterDamageGiven(PlayerChoiceContext ctx, Creature? dealer, DamageResult result,
        ValueProp props, Creature target, CardModel? cardSource)
    {
        if (dealer == Owner && result.Receiver.Side != Owner.Side && props.IsPoweredAttack() && result.UnblockedDamage > 0)
            Reception.Trials.Hit(result.UnblockedDamage);
        return Task.CompletedTask;
    }

    public override Task AfterDamageReceived(PlayerChoiceContext ctx, Creature target, DamageResult result,
        ValueProp props, Creature? dealer, CardModel? cardSource)
    {
        if (result.Receiver == Owner && dealer != null &&
            dealer.Side != Owner.Side && props.IsPoweredAttack())
        {
            if (result.UnblockedDamage > 0) Reception.Hurt();
            if (result.BlockedDamage > 0) Reception.Trials.Blocked(result.BlockedDamage);
        }
        return Task.CompletedTask;
    }

    internal static async Task Show(PlayerChoiceContext ctx, Player player)
    {
        if (!player.Creature.HasPower<LibrarianCombatRulesPower>())
            await PowerCmd.Apply<LibrarianCombatRulesPower>(ctx, player.Creature, 1, player.Creature, null, silent: true);
        if (player.Creature.GetPower<LibrarianCombatRulesPower>() is { } rules)
        {
            rules.Reception.UpdateCoins(player.Creature.GetPowerAmount<PageEmotionPower>());
            ReceptionHud.Attach(rules.Reception);
        }
    }

    internal override string? LiveDetails
    {
        get
        {
            if (Owner.Player is not { } player) return null;
            var lines = new List<string>();
            lines.Add(Reception.Progress + (Reception.BookmarkUsed ? " · 书签已用" : " · 可指定借阅一次"));
            if (Reception.Floor != null) lines.Add(Reception.History);
            if (Reception.Floor is { } floor)
                lines.Add("楼层课题 · " + Reception.Trials.For(floor).Label + "。 " + FloorTrial.Reward);
            var duplicates = player.Deck.Cards.GroupBy(card => card.Id).Where(group => group.Count() > 1)
                .Select(group => $"{group.First().Title} ×{group.Count()}").ToArray();
            lines.Add(IndexState.IsUnique(player)
                ? "独一已生效。永久牌组中没有重名牌。"
                : "独一未生效。重名牌有 " + string.Join("、", duplicates) + "。");
            int tempo = Owner.GetPowerAmount<PageTempoPower>();
            int bind = Owner.GetPowerAmount<IndexBindPower>();
            int core = Owner.GetPower<KeyPageStatusPower>()?.BonusSpeed ?? 0;
            lines.Add($"有效速度 {PageCombat.Speed(Owner)}（基础 3" +
                (core > 0 ? $"，核心加值 {core}" : "") + $"，迅捷 {tempo}，束缚 {bind}）。");
            if (player.GetRelic<SayoKeyPage>() != null)
                lines.Add($"紗世之页 · 每段斩击打穿格挡时施加 {SayoKeyPage.BleedStacks} 流血。斩击已有流血的敌人时该段伤害提高 {SayoKeyPage.DamageBonus} 点。");
            if (player.GetRelic<IndexDirectiveRelic>() is { } directive)
                lines.Add($"指令 · 对指令目标的伤害提高 25%。每回合首次伤到指令目标，下回合获得 1 力量和 1 敏捷。击杀目标回复 4 生命。剑刃解放进度 {directive.DisplayAmount}/6。");
            if (player.PlayerCombatState?.AllCards.OfType<LorPage>().Any(card => card.Has(PageSetting.Furioso)) == true)
            {
                var (attacks, workshops) = LorPage.FuriosoProgress(player);
                lines.Add($"Furioso · 已打出 {attacks} 种其他攻击，工坊武器 {workshops}/9。" +
                    (workshops >= 9 ? "现为 0 费。" : $"当前减 {Math.Min(2, attacks / 2)} 费。"));
            }
            return string.Join("\n", lines);
        }
    }
}
