using BaseLib.Abstracts;
using BaseLib.Utils;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;

namespace T2Mod.Powers;

/// <summary>
/// 指令目标 —— 标记在敌人身上的 debuff（「食指」专属遗物的核心）。
///
/// 效果：**玩家**对它造成的伤害 ×1.25（+25%）。
///
/// 写法照抄原版 <c>VulnerablePower</c>（脆弱）：同样是「挂在被打目标身上的、
/// 改乘法伤害的、回合末消失的」debuff。
/// ⚠️ `ModifyDamageMultiplicative` 的返回值语义是**倍率**（脆弱返回 1.5），
/// 不是修改后的伤害值 —— 参数名 `amount` 有误导性。
///
/// 生命周期由遗物 <c>IndexDirectiveRelic</c> 管理：玩家回合开始时施加 1 层，
/// 该回合结束时解除（与 Vulnerability 一样按层数走 Counter 递减）。
/// </summary>
public sealed class DirectiveTargetPower : CustomPowerModel
{
    public override PowerType Type => PowerType.Debuff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override List<(string, string)> Localization => new PowerLoc(
        Title: "指令目标",
        Description: "玩家对其造成的伤害提高 25%。回合结束时解除。",
        SmartDescription: "",
        ExtraLoc: []
    );

    // 能力图标（规则与遗物一致：指向 .pck 内的 .ctex）。骨架阶段复用已有图标。
    public override string CustomPackedIconPath => "res://mod/ominous_force_power.ctex";
    public override string CustomBigIconPath => "res://mod/ominous_force_power.ctex";
    public override string CustomBigBetaIconPath => "res://mod/ominous_force_power.ctex";

    /// <summary>
    /// 玩家对「指令目标」造成的伤害 ×1.25。
    /// 只对**自己**（<c>Owner</c> = 被标记的敌人）且**由玩家造成**的伤害生效 ——
    /// 敌人之间的伤害、以及非玩家来源不受影响。
    /// </summary>
    public override decimal ModifyDamageMultiplicative(Creature? target, decimal amount, ValueProp props,
                                                       Creature? dealer, CardModel? cardSource, CardPlay? cardPlay)
    {
        if (target != Owner)
            return 1m;

        // dealer.Player 非空 = 伤害来自某个玩家
        if (dealer?.Player == null)
            return 1m;

        return 1.25m;
    }
}
