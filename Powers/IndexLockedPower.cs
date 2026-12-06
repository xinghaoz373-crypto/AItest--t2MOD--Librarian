using BaseLib.Abstracts;
using BaseLib.Utils;
using MegaCrit.Sts2.Core.Entities.Powers;
using T2Mod.Relics;

namespace T2Mod.Powers;

/// <summary>
/// 未解禁 —— 本场战斗**尚未**获得「剑刃解放」时的提示状态（图标由用户指定：`解禁中……`）。
///
/// **它不是惩罚**，只是让玩家知道「还差什么」：三张受「仅自身处于剑刃解放时可用」限制的牌
/// （一剑斩首 / 斩尽杀绝 / 激流送葬）此时打不出去、卡面变灰，
/// 身上挂这个状态就能一眼明白原因。
///
/// 生命周期由遗物 <c>IndexDirectiveRelic</c> 管：
///   * 玩家回合开始时若尚未解禁 → 挂上；
///   * 拿到「剑刃解放」→ 立刻移除；
///   * 战斗结束 → Power 自然消失，下一场战斗重新挂。
///
/// ⚠️ 用 <c>Debuff</c> 是为了让它显示在**负面状态**那一行 —— 图标本身就是锁链刀刃的
/// 「未解锁」意象，放增益行会让人以为是好 buff。
/// </summary>
public sealed class IndexLockedPower : T2Power
{
    public override PowerType Type => PowerType.Debuff;

    /// <summary>不叠加：每场战斗只该有一个。</summary>
    public override PowerStackType StackType => PowerStackType.Single;

    public override List<(string, string)> Localization => new PowerLoc(
        Title: "未解禁",
        Description: "指令要求本场打出 6 张名称不同的卡牌，以开启剑刃解放。也可连续打出剑刃解放Ⅰ、Ⅱ、Ⅲ。",
        SmartDescription: "",
        ExtraLoc: []
    );

    protected override string T2IconPath => "res://mod/eff_locked.ctex";
    internal override string? LiveDetails => Owner.Player?.GetRelic<IndexDirectiveRelic>() is { } directive
        ? $"指令进度 {directive.DisplayAmount}/6 张。" : null;
}
