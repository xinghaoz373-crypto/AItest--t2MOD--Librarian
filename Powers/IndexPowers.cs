using BaseLib.Abstracts;
using BaseLib.Utils;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using T2Mod.Relics;

namespace T2Mod.Powers;

// ════════════════════════════════════════════════════════════════════════
// 食指示威的三个自定义机制。表里其余的机制都用原版的：
//   力量/强壮 → StrengthPower、虚弱 → WeakPower、活力 → VigorPower、易伤 → VulnerablePower
//
// ⚠️ 关于「回合结束时失效」：**Power 的层数不会自动递减** ——
//    `PowerCmd.TickDownDuration` 是每个 duration 型能力**自己**在某个钩子里调的
//    （脆弱/虚弱是在**敌方**回合结束时调）。所以下面每个能力的生命周期都是**自己显式管**的。
// ════════════════════════════════════════════════════════════════════════

/// <summary>
/// 易损 —— **加法**易伤。每有一层，受到的伤害**提高 1 点**（`ModifyDamageAdditive` 返回「加多少」）。
///
/// ⚠️ 与原版 <c>VulnerablePower</c> 是**两个不同机制**，别混：
///   * **易伤** = 原版脆弱，乘法（×1.5）
///   * **易损** = 本能力，加法（每层 +1 点）
///
/// 卡面写「本回合施加 2 易损」→ 所以本能力挂上后**在本回合结束时自动解除**。
/// </summary>
public sealed class IndexFragilePower : CustomPowerModel
{
    public override PowerType Type => PowerType.Debuff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override List<(string, string)> Localization => new PowerLoc(
        Title: "易损",
        Description: "每有一层，受到的伤害提高 1 点。回合结束时解除。",
        SmartDescription: "",
        ExtraLoc: []
    );

    public override string CustomPackedIconPath => "res://mod/ominous_force_power.ctex";
    public override string CustomBigIconPath => "res://mod/ominous_force_power.ctex";
    public override string CustomBigBetaIconPath => "res://mod/ominous_force_power.ctex";

    /// <summary>受到的伤害每层 +1 点（返回值是「加多少」，不是加完是多少）。</summary>
    public override decimal ModifyDamageAdditive(Creature? target, decimal amount, ValueProp props,
                                                Creature? dealer, CardModel? cardSource, CardPlay? cardPlay)
    {
        return target == Owner ? Amount : 0m;
    }

    /// <summary>玩家回合结束时解除（「本回合」语义）。</summary>
    public override async Task AfterSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side,
                                               IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player)
            return;

        await PowerCmd.ModifyAmount(choiceContext, this, -Amount, Owner, null, false);
    }
}

/// <summary>
/// 力量流失 —— **本回合**力量下降 <see cref="PowerModel.Amount"/> 点（用负的加法伤害修正实现）。
///
/// 一个能力覆盖四处用法，因为它们的语义相同 —— 都是「承载者在回合结束前，力量 -N」：
///   * 苦行之刃「使用时**自身**本回合失去 4(2) 力量」
///   * 铁索捆缚「命中使**敌方**本回合失去 2(4) 力量」
///   * 一剑斩首 / 斩尽杀绝「命中使敌方失去与受到伤害等值的本回合力量」
///   * 激流送葬「失去 2 临时力量」
///   * 束缚结算出的「下回合临时失去等量力量」
///
/// ⚠️ 与用原版 <c>TemporaryStrengthPower</c> 的区别：**界面上「力量」那个数字不会变**，
/// 而是显示成本状态图标。数值结算完全等价（力量本来就是加法伤害修正），
/// 且生命周期完全由自己掌控（原版那条路要给能力指定一个「来源模型」，而这些卡来源不唯一）。
/// </summary>
public sealed class IndexStrengthLossPower : CustomPowerModel
{
    public override PowerType Type => PowerType.Debuff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override List<(string, string)> Localization => new PowerLoc(
        Title: "力量流失",
        Description: "本回合力量下降 {Amount} 点（伤害降低等量）。回合结束时恢复。",
        SmartDescription: "",
        ExtraLoc: []
    );

    public override string CustomPackedIconPath => "res://mod/ominous_force_power.ctex";
    public override string CustomBigIconPath => "res://mod/ominous_force_power.ctex";
    public override string CustomBigBetaIconPath => "res://mod/ominous_force_power.ctex";

    /// <summary>承载者造成的伤害降低 <c>Amount</c> 点（负的加法修正）。</summary>
    public override decimal ModifyDamageAdditive(Creature? target, decimal amount, ValueProp props,
                                                Creature? dealer, CardModel? cardSource, CardPlay? cardPlay)
    {
        return dealer == Owner ? -Amount : 0m;
    }

    /// <summary>承载者回合结束时恢复。</summary>
    public override async Task AfterSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side,
                                               IEnumerable<Creature> participants)
    {
        if (Owner == null || side != Owner.Side)
            return;

        await PowerCmd.ModifyAmount(choiceContext, this, -Amount, Owner, null, false);
    }
}

/// <summary>
/// 束缚 —— 挂在**敌人**身上的延迟力量削减。
///
/// 语义（按用户表的脚注）：**承载者回合结束时层数归零，并在其下回合临时失去等量力量**。
/// 实现：承载者回合结束时把层数换成一层 <see cref="IndexStrengthLossPower"/>
/// （那个能力恰好持续到承载者的下一个回合结束，即「下回合」）。
/// </summary>
public sealed class IndexBindPower : CustomPowerModel
{
    public override PowerType Type => PowerType.Debuff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override List<(string, string)> Localization => new PowerLoc(
        Title: "束缚",
        Description: "回合结束时层数归零，下回合临时失去等量力量。",
        SmartDescription: "",
        ExtraLoc: []
    );

    public override string CustomPackedIconPath => "res://mod/ominous_force_power.ctex";
    public override string CustomBigIconPath => "res://mod/ominous_force_power.ctex";
    public override string CustomBigBetaIconPath => "res://mod/ominous_force_power.ctex";

    /// <summary>承载者回合结束 → 层数换成等量的力量流失。</summary>
    public override async Task AfterSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side,
                                               IEnumerable<Creature> participants)
    {
        var owner = Owner;
        if (owner == null || side != owner.Side)
            return;

        var amount = Amount;
        if (amount <= 0)
            return;

        // 层数归零（清零即被引擎移除）
        await PowerCmd.ModifyAmount(choiceContext, this, -amount, owner, null, false);

        // 换成「下回合临时失去等量力量」
        await PowerCmd.Apply<IndexStrengthLossPower>(choiceContext, owner, amount, null, null, false);
    }
}
