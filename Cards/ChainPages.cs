using BaseLib.Abstracts;
using BaseLib.Utils;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;

namespace T2Mod.Cards;

/// <summary>
/// 连页斩 — 司书卡池的普通攻击牌（骨架），多段伤害。
/// 造成 4 点伤害 2 次，升级 +2 = 6。
/// 是充奖励池的 3 张 Common 牌之一，**不能删**（理由见 <see cref="PageSlash"/>）。
///
/// 卡池归属**不靠特性**：由 <c>LibrarianCardPool.GenerateAllCards</c> 显式列出本类。
/// ⛔ 不要再给本类加 <c>[Pool]</c>，也不要往 ModEntry 里加 AddModel —— 理由见卡池类注释。
/// </summary>
public class ChainPages : ConstructedCardModel
{
    public ChainPages()
        : base(1, CardType.Attack, CardRarity.Common, TargetType.AnyEnemy, true, false)
    {
        WithDamage(4, 2);
    }

    public override List<(string, string)> Localization => new CardLoc(
        Title: "连页斩",
        Description: "#造成 !D! 点伤害 2 次。"
    );

    /// <summary>必须给卡面，理由见 <see cref="StrikeLibrarian.CustomPortraitPath"/>。与书页斩共用「切割」主题卡面。</summary>
    public override string CustomPortraitPath => "res://mod/continuous_slash_card.ctex";

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await DamageCmd.Attack(DynamicVars.Damage.BaseValue)
            .FromCard(this, play)
            .Targeting(play.Target!)
            .WithHitCount(2)
            .Execute(ctx);
    }
}
