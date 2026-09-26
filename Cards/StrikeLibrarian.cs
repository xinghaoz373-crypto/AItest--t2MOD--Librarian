using BaseLib.Abstracts;
using BaseLib.Utils;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;

namespace T2Mod.Cards;

/// <summary>
/// 司书打击 — 基础攻击牌。
/// 造成 6 点伤害，升级 +3 = 9（与原版「打击」同数值）。
///
/// 卡池归属**不靠特性**：由 <c>LibrarianCardPool.GenerateAllCards</c> 显式列出本类。
/// ⛔ 不要再给本类加 <c>[Pool]</c>，也不要往 ModEntry 里加 AddModel —— 理由见卡池类注释。
/// </summary>
public class StrikeLibrarian : ConstructedCardModel
{
    public StrikeLibrarian()
        : base(1, CardType.Attack, CardRarity.Basic, TargetType.AnyEnemy, true, false)
    {
        WithDamage(6, 3);   // 基础 6，升级 +3（增量！）
    }

    public override List<(string, string)> Localization => new CardLoc(
        Title: "司书打击",
        Description: "#造成 !D! 点伤害。"
    );

    /// <summary>
    /// ⚠️ 必须给卡面。若留空（null），BaseLib 的 CustomCardPortraitPath patch 会回落
    /// 到原版 getter，其路径 atlases/card_atlas.sprites/&lt;池&gt;/&lt;entry&gt;.tres 对自定义卡必然不存在，
    /// 返回 null 后被取 .ResourcePath 会 NRE 打死战斗回合循环。
    /// 骨架阶段复用已有 .ctex，不新增美术。
    /// </summary>
    public override string CustomPortraitPath => "res://mod/card_generic_attack.ctex";

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await DamageCmd.Attack(DynamicVars.Damage.BaseValue)
            .FromCard(this, play)
            .Targeting(play.Target!)
            .Execute(ctx);
    }
}
