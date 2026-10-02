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
        // 类别标签必须给 —— 原版按它反查玩家的基础牌，缺了会让「巨大扭蛋」这类
        // 原版内容抛异常卡住流程。见 DEVELOPMENT_LOG §33。
        WithTags(CardTag.Defend);
    }

}
