using MegaCrit.Sts2.Core.Models;
using T2Mod.Cards;
using T2Mod.Characters.KeyPages;
using T2Mod.Relics;

namespace T2Mod.Characters.Factions;

public sealed class CustomFaction : LibrarianFactionBase
{
    public override string FactionTitle => "自定义";
    public override string FactionDescription => "开局选择核心书页，自由转移被动。";
    public override string MechanicTag => "";
    public override int StartingHp => KeyPage.BaseHealth;
    public override RelicPoolModel RelicPool => ModelDb.RelicPool<CustomKeyPageRelicPool>();

    protected override RelicModel[] FactionRelics() => [ModelDb.Relic<CustomKeyPageRelic>()];

    protected override CardModel[] BasicCards() =>
    [
        ModelDb.Card<StrikeLibrarian>(), ModelDb.Card<StrikeLibrarian>(),
        ModelDb.Card<StrikeLibrarian>(), ModelDb.Card<StrikeLibrarian>(),
        ModelDb.Card<DefendLibrarian>(), ModelDb.Card<DefendLibrarian>(),
        ModelDb.Card<DefendLibrarian>(), ModelDb.Card<DefendLibrarian>(),
    ];

    protected override CardModel[] SignatureCards() =>
        [ModelDb.Card<CalmMindCard>(), ModelDb.Card<Page000003>()];
}
