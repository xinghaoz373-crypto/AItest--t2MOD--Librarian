using MegaCrit.Sts2.Core.Models;
using T2Mod.Cards;
using T2Mod.Relics;

namespace T2Mod.Characters.Factions;

/// <summary>
/// 司书 · 流血派。
///
/// 机制标签「流血」——数据里含该标签的书页共 57 张（黑云会/锈链帮/耗子/堇紫泪滴…），
/// 奖励守门会倾向于让它们出现在卡牌奖励里。
/// </summary>
public sealed class BleedFaction : LibrarianFactionBase
{
    public override string FactionTitle => "司书 · 流血";

    public override string FactionDescription =>
        "携紗世之页开战。斩击使敌人掉血时施加 3 层流血。再斩流血的敌人，每段多造成 4 点伤害。\n" +
        "用「后巷规矩」补牌，用「血振纳刀」回能。";

    public override string MechanicTag => "流血";

    /// <summary>
    /// 基础牌：沿用**全流派共享**的 4× 司书打击 + 4× 司书防御。
    /// 流血没有「按卡牌名称计数」的机制，不需要拆成不同名（对比 <c>IndexFaction</c>）。
    /// </summary>
    protected override CardModel[] BasicCards() => new CardModel[]
    {
        ModelDb.Card<StrikeLibrarian>(),
        ModelDb.Card<StrikeLibrarian>(),
        ModelDb.Card<StrikeLibrarian>(),
        ModelDb.Card<StrikeLibrarian>(),
        ModelDb.Card<DefendLibrarian>(),
        ModelDb.Card<DefendLibrarian>(),
        ModelDb.Card<DefendLibrarian>(),
        ModelDb.Card<DefendLibrarian>(),
    };

    /// <summary>
    /// 黑云会的两张招牌书页。「血振纳刀」回能并施加流血，「后巷规矩」命中后补牌。
    /// </summary>
    protected override CardModel[] SignatureCards() => new CardModel[]
    {
        ModelDb.Card<Page406008>(),
        ModelDb.Card<Page406007>(),
    };

    /// <summary>
    /// 紗世的核心书页，也是本流派的起始遗物。
    /// </summary>
    protected override RelicModel[] FactionRelics() => new RelicModel[]
    {
        ModelDb.Relic<SayoKeyPage>(),
    };

    public override RelicPoolModel RelicPool => ModelDb.RelicPool<BleedRelicPool>();
}
