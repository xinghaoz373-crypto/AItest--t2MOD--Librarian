using BaseLib.Abstracts;
using BaseLib.Utils;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;

namespace T2Mod.Cards;

/// <summary>
/// 装订 — 司书卡池的普通技能牌（骨架），大格挡。
/// 获得 13 点格挡，升级 +4 = 17。
/// 是充奖励池的 3 张 Common 牌之一，**不能删**（理由见 <see cref="PageSlash"/>）。
///
/// 卡池归属**不靠特性**：由 <c>LibrarianCardPool.GenerateAllCards</c> 显式列出本类。
/// ⛔ 不要再给本类加 <c>[Pool]</c>，也不要往 ModEntry 里加 AddModel —— 理由见卡池类注释。
/// </summary>
public class BindTome : ConstructedCardModel
{
    public BindTome()
        : base(2, CardType.Skill, CardRarity.Common, TargetType.Self, true, false)
    {
        WithBlock(13, 4);
    }

    public override List<(string, string)> Localization => new CardLoc(
        Title: "装订",
        Description: "#获得 !B! 点格挡。"
    );

    /// <summary>必须给卡面，理由见 <see cref="StrikeLibrarian.CustomPortraitPath"/>。骨架阶段复用已有 .ctex。</summary>
    public override string CustomPortraitPath => "res://mod/ominous_force_card.ctex";

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await CreatureCmd.GainBlock(Owner.Creature, DynamicVars.Block, play, fast: false);
    }
}
