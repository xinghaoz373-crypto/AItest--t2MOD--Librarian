using MegaCrit.Sts2.Core.Models;
using T2Mod.Cards;

namespace T2Mod.Characters.Factions;

/// <summary>
/// 司书 · 流血派。
///
/// 机制标签「流血」——数据里含该标签的书页共 57 张（黑云会/锈链帮/耗子/堇紫泪滴…），
/// 奖励守门会倾向于让它们出现在卡牌奖励里。
/// ⚠️ 骨架阶段「流血」**只是个标签**，尚未实现成 debuff（特效留待后续）。
/// </summary>
public sealed class BleedFaction : LibrarianFactionBase
{
    public override string FactionTitle => "司书 · 流血";

    public override string FactionDescription => "以血为墨，以伤为笔。\n藏书阁中最锋利的一页。";

    public override string MechanicTag => "流血";

    /// <summary>
    /// 招牌牌：
    /// `Page409001` 尝尝锁链？—— 0 费 4 伤害（原始骰子：打击4~4）
    /// `Page607005` 大刀横斩 —— 2 费 2 段 7 伤害（原始骰子：斩击7~6 斩击6~6）
    /// </summary>
    protected override CardModel[] SignatureCards() => new CardModel[]
    {
        ModelDb.Card<Page409001>(),
        ModelDb.Card<Page607005>(),
    };
}
