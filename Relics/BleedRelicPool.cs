using MegaCrit.Sts2.Core.Models;

namespace T2Mod.Relics;

/// <summary>流血流派的专属遗物。游戏会另行从共享池生成普通遗物奖励。</summary>
public sealed class BleedRelicPool : RelicPoolModel
{
    public override string EnergyColorName => "colorless";

    protected override IEnumerable<RelicModel> GenerateAllRelics() => [ModelDb.Relic<SayoKeyPage>()];
}
