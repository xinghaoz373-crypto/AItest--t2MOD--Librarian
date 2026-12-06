using BaseLib.Abstracts;
using BaseLib.Utils;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;

namespace T2Mod.Cards;

/// <summary>
/// 司书打击 — 基础攻击牌。
/// 7 点斩击，打出时积攒情感。
///
/// 卡池归属**不靠特性**：由 <c>LibrarianCardPool.GenerateAllCards</c> 显式列出本类。
/// ⛔ 不要再给本类加 <c>[Pool]</c>，也不要往 ModEntry 里加 AddModel —— 理由见卡池类注释。
/// </summary>
public class StrikeLibrarian : ConstructedCardModel
{
    public StrikeLibrarian()
        : base(1, CardType.Attack, CardRarity.Basic, TargetType.AnyEnemy, true, false)
    {
        WithDamage(7, 3);
        // 类别标签必须给 —— 原版按它反查玩家的基础牌，缺了会让「巨大扭蛋」这类
        // 原版内容抛异常卡住流程。见 DEVELOPMENT_LOG §33。
        WithTags(CardTag.Strike);
        WithTips(SlashHoverTip.For);
    }

    public override List<(string, string)> Localization => new CardLoc("司书打击", "#造成 !D! 点斩击伤害。获得 1 枚情感硬币。");
    public override string CustomPortraitPath => "res://mod/card_generic_attack.ctex";

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await DamageCmd.Attack(DynamicVars.Damage.BaseValue)
            .FromCard(this, play).Targeting(play.Target!).Execute(ctx);
        await PageCombat.GainEmotion(ctx, this);
    }
}
