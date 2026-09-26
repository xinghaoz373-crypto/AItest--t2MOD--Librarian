using MegaCrit.Sts2.Core.Models;
using T2Mod.Cards;

namespace T2Mod.Characters.Factions;

/// <summary>
/// 司书 · 食指派。
///
/// 主题是「独一」这一机制（数据里 7 张，**全部属于食指**），
/// 但**筛选标签取势力「食指」**（17 张）而非机制「独一」（7 张）——
/// 独一太稀疏，一组奖励只有 5.9% 命中，守门重掷 10 次仍有一半概率失败。详见 <see cref="MechanicTag"/>。
/// ⚠️ 骨架阶段「独一」**只是个标签**，尚未实现成实际状态（特效留待后续）。
/// </summary>
public sealed class IndexFaction : LibrarianFactionBase
{
    public override string FactionTitle => "司书 · 食指";

    public override string FactionDescription => "一切皆有指令。\n只需读，然后执行。";

    /// <summary>
    /// ⚠️ 筛选标签用**势力「食指」而不是机制「独一」**：
    /// 「独一」全库只有 7 张，占可抽取池（417 张）的 1.7%，一组奖励 3 张仅 5.9% 命中，
    /// 守门重掷 10 次仍有 **51%** 失败（实机日志已出现「重掷 10 次仍未出现」）。
    /// 「食指」势力有 17 张，失败率降到约 25%。
    /// 匹配口径见 <c>LorPage.HasTag</c>（机制标签与势力都认）。
    /// </summary>
    public override string MechanicTag => "食指";

    /// <summary>
    /// 招牌牌：
    /// `Page605008` 剑刃解放-Ⅰ —— 0 费 4 伤害（原始骰子：斩击4~4）
    /// `Page505001` 指令所向 —— 2 费 2 段 5 伤害（原始骰子：突刺5~5 突刺5~4）
    /// </summary>
    protected override CardModel[] SignatureCards() => new CardModel[]
    {
        ModelDb.Card<Page605008>(),
        ModelDb.Card<Page505001>(),
    };
}
