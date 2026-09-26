using BaseLib.Abstracts;
using BaseLib.Utils;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;

namespace T2Mod.Cards;

/// <summary>
/// 书页斩 — 司书卡池的普通攻击牌（骨架）。
/// 造成 7 点伤害，升级 +3 = 10。
///
/// ⚠️ 卡的稀有度**不能是 Basic**（除非池里另有非 Basic 的牌）。
/// 奖励抽稀有度只抽 Common/Uncommon/Rare（`CardRarityOdds.cs` 的 odds 表里没有 Basic），
/// 而 `GetNextAllowedRarity` 的环绕循环是 Common→Uncommon→Rare→Common、**永远到不了 Basic**，
/// 所以「池内全是 Basic」会让 `CardFactory` 抛 InvalidOperationException，第一次战斗奖励就崩。
/// 本类正是为此而加的 3 张 Common 牌之一，**不能删**。
///
/// 卡池归属**不靠特性**：由 <c>LibrarianCardPool.GenerateAllCards</c> 显式列出本类。
/// ⛔ 不要再给本类加 <c>[Pool]</c>，也不要往 ModEntry 里加 AddModel —— 理由见卡池类注释。
/// </summary>
public class PageSlash : ConstructedCardModel
{
    public PageSlash()
        : base(1, CardType.Attack, CardRarity.Common, TargetType.AnyEnemy, true, false)
    {
        WithDamage(7, 3);
    }

    public override List<(string, string)> Localization => new CardLoc(
        Title: "书页斩",
        Description: "#造成 !D! 点伤害。"
    );

    /// <summary>必须给卡面，理由见 <see cref="StrikeLibrarian.CustomPortraitPath"/>。骨架阶段复用已有 .ctex。</summary>
    public override string CustomPortraitPath => "res://mod/continuous_slash_card.ctex";

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await DamageCmd.Attack(DynamicVars.Damage.BaseValue)
            .FromCard(this, play)
            .Targeting(play.Target!)
            .Execute(ctx);
    }
}
