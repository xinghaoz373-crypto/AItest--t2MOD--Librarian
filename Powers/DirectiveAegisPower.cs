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

namespace T2Mod.Powers;

/// <summary>
/// 指令加护 —— 卡牌「指令加护」施加的**本回合**增益：
/// 每命中一次「指令目标」，就获得 <see cref="PowerModel.Amount"/> 点格挡
/// （卡牌基础 4，升级后 6）。
///
/// 结构上与原版 <c>AfterimagePower</c>（每打出一张牌获得格挡）几乎一样：
/// 都是「挂在自己身上的能力 + 在 <c>AfterDamageGiven</c> 里给格挡」，
/// 给格挡的写法也照抄它 —— <c>CreatureCmd.GainBlock(Owner, amount, ValueProp.Unpowered, null)</c>。
///
/// ⚠️ 关于「本回合」的生命周期（查证过的关键机制）：
/// **Power 的层数不会自动递减** —— `PowerCmd.TickDownDuration` 是每个 duration 型能力
/// **自己**在某个钩子里调的（脆弱/虚弱/易伤护甲各调各的，脆弱是在**敌方**回合结束时调）。
/// 所以这里用 <c>Counter</c> 存「每次格挡量」不会自己掉，也不需要调 TickDownDuration；
/// 到期由本类自己在**玩家**回合结束时清空层数（清零即被引擎移除），照抄原版
/// <c>EnergyDebtPower</c> 的做法。
/// </summary>
public sealed class DirectiveAegisPower : CustomPowerModel
{
    public override PowerType Type => PowerType.Buff;

    /// <summary>层数 = 每次格挡量（不是回合数）。不叠加回合，玩家一回合内打出多张会叠加数值。</summary>
    public override PowerStackType StackType => PowerStackType.Counter;

    public override List<(string, string)> Localization => new PowerLoc(
        Title: "指令加护",
        Description: "本回合中，每命中一次指令目标，获得 {Amount} 点格挡。",
        SmartDescription: "",
        ExtraLoc: []
    );

    public override string CustomPackedIconPath => "res://mod/ominous_force_power.ctex";
    public override string CustomBigIconPath => "res://mod/ominous_force_power.ctex";
    public override string CustomBigBetaIconPath => "res://mod/ominous_force_power.ctex";

    /// <summary>命中「指令目标」→ 获得格挡。</summary>
    public override async Task AfterDamageGiven(PlayerChoiceContext choiceContext, Creature? dealer, DamageResult result,
                                               ValueProp props, Creature target, CardModel? cardSource)
    {
        if (dealer != Owner)
            return;
        if (!target.HasPower<DirectiveTargetPower>())
            return;

        await CreatureCmd.GainBlock(Owner, Amount, ValueProp.Unpowered, null, fast: true);
    }

    /// <summary>玩家回合结束时失效（「本回合」）。</summary>
    public override async Task AfterSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side,
                                               IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player)
            return;

        // 层数归零 → 引擎自动移除该能力（与 EnergyDebtPower 的收尾方式一致）
        await PowerCmd.ModifyAmount(choiceContext, this, -Amount, Owner, null, false);
    }
}
