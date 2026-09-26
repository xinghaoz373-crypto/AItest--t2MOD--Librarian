using BaseLib.Abstracts;
using BaseLib.Utils;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;

namespace T2Mod.Cards;

/// <summary>
/// 司书防御 — 基础技能牌。
/// 获得 5 点格挡，升级 +3 = 8（与原版「防御」同数值）。
///
/// 卡池归属**不靠特性**：由 <c>LibrarianCardPool.GenerateAllCards</c> 显式列出本类。
/// ⛔ 不要再给本类加 <c>[Pool]</c>，也不要往 ModEntry 里加 AddModel —— 理由见卡池类注释。
/// </summary>
public class DefendLibrarian : ConstructedCardModel
{
    public DefendLibrarian()
        : base(1, CardType.Skill, CardRarity.Basic, TargetType.Self, true, false)
    {
        WithBlock(5, 3);    // 基础 5，升级 +3（增量！）
    }

    public override List<(string, string)> Localization => new CardLoc(
        Title: "司书防御",
        Description: "#获得 !B! 点格挡。"
    );

    /// <summary>必须给卡面，理由见 <see cref="StrikeLibrarian.CustomPortraitPath"/>。</summary>
    public override string CustomPortraitPath => "res://mod/card_generic_defend.ctex";

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        // 格挡必须用 CreatureCmd.GainBlock（BlockCmd 在 sts2.dll 里根本不存在）
        await CreatureCmd.GainBlock(Owner.Creature, DynamicVars.Block, play, fast: false);
    }
}
