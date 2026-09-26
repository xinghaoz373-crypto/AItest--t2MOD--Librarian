using BaseLib.Abstracts;
using BaseLib.Utils;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;

namespace T2Mod.Powers;

/// <summary>
/// 剑刃解放 —— 「食指」专属遗物的终极奖励：每场战斗首次使用 6 张**名称不同**的卡牌时获得。
///
/// 效果：**能量上限 +1**（+1 力量由遗物在施加本能力时一并给出，见
/// <c>IndexDirectiveRelic</c>）。
///
/// 「能量上限 +1」用的是引擎官方的虚方法 <see cref="ModifyMaxEnergy"/> ——
/// 原版 <c>DemesnePower</c> / <c>PyrePower</c> / <c>FriendshipPower</c> 都是这么做的，
/// 不需要自己去改玩家的能量字段（那样既容易漏掉 UI 刷新，也很可能在回合结算时被覆盖）。
///
/// 持续：本场战斗（Power 战斗结束自然消失，所以每场战斗都能重新触发）。
/// </summary>
public sealed class BladeLiberationPower : CustomPowerModel
{
    public override PowerType Type => PowerType.Buff;

    /// <summary>不叠加：每场战斗只该有一个。</summary>
    public override PowerStackType StackType => PowerStackType.Single;

    public override List<(string, string)> Localization => new PowerLoc(
        Title: "剑刃解放",
        Description: "能量上限 +1。",
        SmartDescription: "",
        ExtraLoc: []
    );

    public override string CustomPackedIconPath => "res://mod/ominous_force_power.ctex";
    public override string CustomBigIconPath => "res://mod/ominous_force_power.ctex";
    public override string CustomBigBetaIconPath => "res://mod/ominous_force_power.ctex";

    /// <summary>能量上限 +1（只对持有者本人）。</summary>
    public override decimal ModifyMaxEnergy(Player player, decimal amount)
    {
        return player == Owner.Player ? amount + 1m : amount;
    }
}
