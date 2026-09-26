using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.RelicPools;

namespace T2Mod.Relics;

/// <summary>
/// 食指的**专属遗物池**。
///
/// ⛔ 为什么必须存在（2026-09-26 第二次实机事故，见 DEVELOPMENT_LOG §25）：
/// **遗物必须在某个池里** —— `RelicModel.Pool` 会遍历 `ModelDb.AllRelicPools` 找
/// `AllRelicIds` 含该遗物的池，**一个都没命中就抛 `InvalidOperationException:
/// Sequence contains no matching element`**（和 `CardModel.Pool` 是同一类陷阱，见 §20）。
///
/// 我最初为了「专属」而让遗物**不进任何池**，结果选人界面读遗物描述时
/// （`ApplyCharacterPanel` → `RelicModel.DynamicDescription` → `EnergyIconHelper.GetPool`
/// → `RelicModel.Pool`）就抛了 → 回调中断 → **点食指没生效、开局仍是默认的流血**。
/// 症状和 §21 一模一样（点了不生效），但根因完全不同。
///
/// 正确做法就是这个池：**显式列出共享池的全部遗物 + 食指自己的专属遗物**。
///   * 专属：只有食指的 `RelicPool` 指向它，其他角色永远刷不到食指的遗物；
///   * 不掏空普通奖励：共享池的内容原样带上，普通遗物奖励照常。
///
/// ⚠️ `SharedRelicPool.AllRelics` 是 **public**，所以可以直接拼；
/// 而 `GenerateAllRelics` 是 protected，不能从外部调（这正是要拼 `AllRelics` 的原因）。
///
/// ⚠️ `IndexDirectiveRelic` 用 `autoAdd: false` 构造（不调 `AddModel`），
/// 因此**不会**被 `ConcatModelsFromMods` 再注入一次 —— 本池里它只会出现一次，不会重复。
/// </summary>
public class IndexRelicPool : RelicPoolModel
{
    /// <summary>复用原版无色遗物的能量图标色名（与 `SharedRelicPool` 一致）。</summary>
    public override string EnergyColorName => "colorless";

    /// <summary>共享池的全部遗物 + 食指专属遗物。</summary>
    protected override IEnumerable<RelicModel> GenerateAllRelics()
    {
        return ModelDb.RelicPool<SharedRelicPool>().AllRelics
            .Concat(new[] { ModelDb.Relic<IndexDirectiveRelic>() });
    }
}
