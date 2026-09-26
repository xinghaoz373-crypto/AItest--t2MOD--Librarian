using BaseLib.Abstracts;
using BaseLib.Utils;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using T2Mod.Powers;

namespace T2Mod.Cards;

// ────────────────────────────────────────────────────────────────────────
// 「卦象」页 —— 乾 / 坤（原页 701021 / 701022）。
//
// 这两张来自抓取数据里当初被**跳过**的 12 张「装备」页（`骰子与效果` 为 `-`，
// 按生成器规则不产卡）。它们做成了 `CardType.Power`，原因有二：
//
//   1. **修 bug（必须）**：商店固定有一个 Power 卡槽
//      （`MerchantInventory._coloredCardTypes` = Attack, Attack, Skill, Skill, **Power**），
//      池里一张 Power 都没有时 `CardFactory.CreateForMerchant` 会抛异常 → **进商店黑屏**。
//   2. **忠于原页**：「装备」在 LoR 里是**持续生效**的页面，正对应 StS2 的 Power 牌。
//
// ⚠️ 其余 10 张装备页**没有实现**：它们的效果多依赖「指定 1 名友方角色」这类
// **多人/同伴机制**（如「未署名合同」系列的互换、傀儡线），在 StS2 里没有对应概念，
// 硬凑就是瞎编 —— 等用户给设计。
//
// 数值取自数据原文：
//   乾：「[装备时] 这一幕中使自身获得 1 层强壮 且击中目标时伤害与混乱伤害+2」
//   坤：「[装备时] 这一幕中使自身获得 1 层忍耐 且被击中时所受伤害与混乱伤害-30%」
// 两张都是「本回合」效果，故配套能力在承载者回合结束时自清（见 TrigramPowers.cs）。
// ────────────────────────────────────────────────────────────────────────

/// <summary>乾（原页 701021）—— 0 费**能力**牌：本回合造成的伤害提高 2 点（升级 3 点）。</summary>
public sealed class Page701021 : IndexCard
{
    public Page701021() : base(0, CardType.Power, CardRarity.Rare, TargetType.Self)
    {
        WithVar("Bonus", 2, 1);
    }

    public override List<(string, string)> Localization => new CardLoc(
        Title: "乾",
        Description: "#本回合造成的伤害提高 {Bonus} 点。"
    );

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await PowerCmd.Apply<QianPower>(ctx, Owner.Creature, DynamicVars["Bonus"].IntValue, Owner.Creature, this, false);
    }
}

/// <summary>坤（原页 701022）—— 0 费**能力**牌：本回合受到的伤害降低 30%（升级 40%）。</summary>
public sealed class Page701022 : IndexCard
{
    public Page701022() : base(0, CardType.Power, CardRarity.Rare, TargetType.Self)
    {
        // 层数存的是**减伤百分比**（30 = 降低 30%），能力的 ModifyDamageMultiplicative 据此算倍率
        WithVar("Mitigation", 30, 10);
    }

    public override List<(string, string)> Localization => new CardLoc(
        Title: "坤",
        Description: "#本回合受到的伤害降低 {Mitigation}%。"
    );

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await PowerCmd.Apply<KunPower>(ctx, Owner.Creature, DynamicVars["Mitigation"].IntValue, Owner.Creature, this, false);
    }
}
