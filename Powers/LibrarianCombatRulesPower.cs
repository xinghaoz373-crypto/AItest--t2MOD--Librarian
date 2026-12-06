using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using T2Mod.Cards;
using T2Mod.Relics;

namespace T2Mod.Powers;

public sealed class LibrarianCombatRulesPower : PageStatusPower
{
    protected override string TitleText => "司书常驻规则";
    protected override string DescriptionText => "显示本场战斗的遗物被动、独一、速度与武器进度。";
    protected override string T2IconPath => "res://mod/relic_directive.ctex";
    public override bool ShouldPlayVfx => false;

    internal static async Task Show(PlayerChoiceContext ctx, Player player)
    {
        if (!player.Creature.HasPower<LibrarianCombatRulesPower>())
            await PowerCmd.Apply<LibrarianCombatRulesPower>(ctx, player.Creature, 1, player.Creature, null, silent: true);
    }

    internal override string? LiveDetails
    {
        get
        {
            if (Owner.Player is not { } player) return null;
            var lines = new List<string>();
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
