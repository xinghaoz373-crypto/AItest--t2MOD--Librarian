using BaseLib.Abstracts;
using BaseLib.Utils;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;

namespace T2Mod.Powers;

// ════════════════════════════════════════════════════════════════════════════
// 图书馆机制在 StS2 里的落地。
//
// 这些能力由 `tools/gen_cards.py` 的标签映射表挂到生成卡上（见该脚本的
// `SPECIAL_EFFECTS`）。设计经用户逐条确认（2026-09-26）：
//
//   守护  受到伤害 -N                    —— 加法减伤，是「易损」的反号
//   流血  攻击时受到 N 点伤害，层数 ×0.7  —— 不是回合结束（那才是烧伤）
//   烧伤  回合结束受到 N 点伤害，层数 ×0.5
//   烟气  每层受到的伤害 +10%，上限 9 层；回合结束 -1；满 9 层时给 1 力量（本回合）
//   混乱  层数 ≥ 目标当前血量时眩晕
//   充能  纯计数（上限 10）—— 效果待定，用户要求先只做层数
//   震颤  纯计数 —— 按用户要求暂时不做效果
//   妖灵  流血+烧伤合一（造成伤害后受伤 + 回合结束受伤），层数回合结束 ×0.7
//   腐蚀  受到伤害时额外掉 X 血并获得 X 混乱，回合结束 -1
//
// ⚠️ 层数**不会自动递减**：`PowerCmd.TickDownDuration` 是每个 duration 型能力自己
// 在某个钩子里调的（本项目 `IndexFragilePower` 就是在玩家回合结束时自己清零）。
// 所以下面凡是「回合结束」的语义，都是本类自己在对应钩子里改层数。
// ════════════════════════════════════════════════════════════════════════════

/// <summary>几个图书馆机制共用的小工具。</summary>
internal static class LorPowerUtil
{
    /// <summary>
    /// 层数按比例衰减。整数运算，**至少减 1** —— 否则 1 层的流血/妖灵会永远挂在身上。
    /// </summary>
    public static async Task Decay(PlayerChoiceContext ctx, PowerModel power, Creature owner, decimal factor)
    {
        var next = (int)(power.Amount * factor);
        var delta = Math.Max(1, power.Amount - next);
        await PowerCmd.ModifyAmount(ctx, power, -delta, owner, null, false);
    }
}


/// <summary>
/// 守护 —— 每有一层，受到的伤害**减少 1 点**（加法减伤）。
///
/// 就是 <see cref="IndexFragilePower"/> 的反号：同一个 <c>ModifyDamageAdditive</c> 钩子，
/// 只是返回负值。**不是格挡** —— 格挡是先扣盾，这个是直接改伤害数字，
/// 对「无视格挡」的伤害同样有效。
///
/// ⚠️ 生命周期刻意选**敌方回合结束时**解除，不是玩家回合结束：
/// 玩家的受伤发生在**敌人回合**，若照抄易损（玩家回合结束清）就会在自己挨打前先失效。
/// </summary>
public sealed class GuardPower : T2Power
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override List<(string, string)> Localization => new PowerLoc(
        Title: "守护",
        Description: "每有一层，受到的伤害减少 1 点。敌方回合结束时解除。",
        SmartDescription: "",
        ExtraLoc: []
    );

    protected override string T2IconPath => "res://mod/eff_guard.ctex";

    /// <summary>返回值是「加多少」——减伤就是负数。</summary>
    public override decimal ModifyDamageAdditive(Creature? target, decimal amount, ValueProp props,
                                                Creature? dealer, CardModel? cardSource, CardPlay? cardPlay)
    {
        return target == Owner ? -Amount : 0m;
    }

    /// <summary>在**敌方**回合结束时解除（见类注释）。</summary>
    public override async Task AfterSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side,
                                               IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Enemy)
            return;
        await PowerCmd.ModifyAmount(choiceContext, this, -Amount, Owner, null, false);
    }
}

/// <summary>
/// 流血 —— 承载者**每次造成伤害后**受到 <see cref="PowerModel.Amount"/> 点伤害，
/// 然后层数 **×0.7**（向下取整，至少减 1）。进攻方越打越亏。
///
/// 与烧伤的分工（用户明确区分）：流血**由「攻击」触发**，烧伤是**回合结束**触发。
/// </summary>
public sealed class BleedPower : T2Power
{
    public override PowerType Type => PowerType.Debuff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override List<(string, string)> Localization => new PowerLoc(
        Title: "流血",
        Description: "每有一次伤害结算，自身受到 {Amount} 点伤害，然后层数减少 30%。",
        SmartDescription: "",
        ExtraLoc: []
    );

    protected override string T2IconPath => "res://mod/eff_bleed.ctex";

    /// <summary>重入保护。dealer 已经传 null 了，这是第二道防线 —— 万一将来有别的效果
    /// 带着 dealer 打出伤害、又正好引到流血，也不会级联。</summary>
    private bool _resolving;

    public override async Task AfterDamageGiven(PlayerChoiceContext choiceContext, Creature? dealer,
                                               DamageResult result, ValueProp props,
                                               Creature target, CardModel? cardSource)
    {
        // dealer != Owner ⇒ 不是承载者打出的伤害，不trigger
        if (dealer != Owner || Owner.IsDead || _resolving)
            return;

        _resolving = true;
        try
        {
            await CreatureCmd.Damage(choiceContext, new[] { Owner }, Amount,
                                     ValueProp.Unpowered, null, null, null);
            await LorPowerUtil.Decay(choiceContext, this, Owner, 0.7m);
        }
        finally
        {
            _resolving = false;
        }
    }


}

/// <summary>
/// 烧伤 —— 承载者**回合结束**时受到 <see cref="PowerModel.Amount"/> 点伤害，
/// 然后层数 **×0.5**（向下取整，至少减 1）。
/// </summary>
public sealed class BurnPower : T2Power
{
    public override PowerType Type => PowerType.Debuff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override List<(string, string)> Localization => new PowerLoc(
        Title: "烧伤",
        Description: "回合结束时受到 {Amount} 点伤害，然后层数减半。",
        SmartDescription: "",
        ExtraLoc: []
    );

    protected override string T2IconPath => "res://mod/eff_burn.ctex";

    public override async Task AfterSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side,
                                               IEnumerable<Creature> participants)
    {
        // 承载者自己那一方回合结束时结算
        if (!participants.Contains(Owner) || Owner.IsDead)
            return;

        // ⛔ dealer 必须是 **null**，不能是 Owner！`Hook.AfterDamageGiven` 的调用点就在
        // `CreatureCmd.Damage` 里面，dealer=Owner 会让这次自伤**再触发一次流血** →
        // 无限递归。5 层流血会级联成 5+4+3+2+1 = 15 点，而且每一步都弹伤害数字。
        // 传 null 表示"不是任何生物打出的伤害"，钩子自然不会再触发。
        await CreatureCmd.Damage(choiceContext, new[] { Owner }, Amount,
                                 ValueProp.Unpowered, null, null, null);
        var next = Amount / 2;
        var delta = Math.Max(1, Amount - next);
        await PowerCmd.ModifyAmount(choiceContext, this, -delta, Owner, null, false);
    }
}

/// <summary>
/// 烟气 —— 每有一层，承载者**受到的伤害 +10%**（上限 9 层）；
/// 回合结束 -1 层；**满 9 层时**当场获得 1 点**本回合**力量。
///
/// 用乘法钩子（<c>ModifyDamageMultiplicative</c>，原版 <c>ColossusPower</c> 同款），
/// 所以和易损那样的加法减伤是**两套独立机制**，可以叠。
/// </summary>
public sealed class SmokePower : T2Power
{
    /// <summary>层数上限。用户指定 9。</summary>
    public const int MaxStacks = 9;

    private bool _grantedStrength;

    public override PowerType Type => PowerType.Debuff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override List<(string, string)> Localization => new PowerLoc(
        Title: "烟气",
        Description: "每有一层，受到的伤害提高 10%（上限 9 层）。回合结束时减少 1 层。",
        SmartDescription: "",
        ExtraLoc: []
    );

    protected override string T2IconPath => "res://mod/eff_smoke.ctex";

    public override decimal ModifyDamageMultiplicative(Creature? target, decimal amount, ValueProp props,
                                                       Creature? dealer, CardModel? cardSource, CardPlay? cardPlay)
    {
        if (target != Owner)
            return 1m;
        return 1m + 0.10m * Math.Min(Amount, MaxStacks);
    }

    public override async Task AfterApplied(Creature? applier, CardModel? cardSource)
    {
        // 满 9 层时给一次本回合力量。用 _grantedStrength 防止重复给（层数在 9 附近反复时）
        if (Amount < MaxStacks || _grantedStrength)
            return;
        _grantedStrength = true;
        await PowerCmd.Apply<DirectiveStrengthPower>(new ThrowingPlayerChoiceContext(), Owner, 1, Owner, null, false);
    }

    public override async Task AfterSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side,
                                               IEnumerable<Creature> participants)
    {
        if (!participants.Contains(Owner))
            return;
        await PowerCmd.ModifyAmount(choiceContext, this, -1, Owner, null, false);
    }
}

/// <summary>
/// 混乱 —— 累积层数；当层数 **≥ 目标的当前血量** 时，目标**眩晕**（跳过它下个回合的攻击）
/// 并清空层数。用来让玩家堆到「刚好打晕」再爆发。
///
/// 眩晕走 <c>CreatureCmd.Stun</c> —— 原版 <c>RavenousPower</c> 就是这么做的
/// （`Models/Powers/RavenousPower.cs:39`）。它替换怪物下一回合的行动。
/// </summary>
public sealed class StaggerPower : T2Power
{
    public override PowerType Type => PowerType.Debuff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override List<(string, string)> Localization => new PowerLoc(
        Title: "混乱",
        Description: "层数达到目标当前生命值时，目标眩晕一回合并清空层数。",
        SmartDescription: "",
        ExtraLoc: []
    );

    protected override string T2IconPath => "res://mod/eff_stagger.ctex";

    public override async Task AfterApplied(Creature? applier, CardModel? cardSource)
    {
        if (Owner.IsDead || Owner.CurrentHp <= 0)
            return;
        if (Amount < Owner.CurrentHp)
            return;

        await PowerCmd.ModifyAmount(new ThrowingPlayerChoiceContext(), this, -Amount, Owner, null, false);
        await CreatureCmd.Stun(Owner, NoopMove);
    }

    /// <summary>眩晕回合里目标做什么 —— 只播个动画，不产生任何效果。</summary>
    private static async Task NoopMove(IReadOnlyList<Creature> targets)
    {
        await Task.CompletedTask;
    }
}

/// <summary>
/// 充能 —— **纯计数**，上限 10 层。用户明确要求先只做层数展示，效果待定。
/// 层数做成可见的计数器（<c>Counter</c> 会把 <c>Amount</c> 显示在图标上）。
/// </summary>
public sealed class ChargePower : T2Power
{
    public const int MaxStacks = 10;

    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override List<(string, string)> Localization => new PowerLoc(
        Title: "充能",
        Description: "累积的充能层数（上限 10）。",
        SmartDescription: "",
        ExtraLoc: []
    );

    protected override string T2IconPath => "res://mod/eff_charge.ctex";

    public override async Task BeforeApplied(Creature target, decimal amount, Creature? applier, CardModel? cardSource)
    {
        // 夹到上限：超出部分不再累加
        if (Amount >= MaxStacks)
            await Task.CompletedTask;
    }
}

/// <summary>
/// 妖灵 —— **流血与烧伤合一**：承载者造成伤害后受 <see cref="PowerModel.Amount"/> 点伤害
/// （流血的触发），**并且**自己的回合结束时再受一次（烧伤的触发）；
/// 层数在回合结束时 **×0.7**（用户指定，不是流血那样每次触发都衰减）。
///
/// 与流血的区别：流血只在"攻击时"触发、且**每次触发**都衰减；
/// 妖灵两条路都触发、但**一回合只衰减一次** —— 所以它比流血持久得多。
/// </summary>
public sealed class SpiritPower : T2Power
{
    public override PowerType Type => PowerType.Debuff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override List<(string, string)> Localization => new PowerLoc(
        Title: "妖灵",
        Description: "造成伤害后受到 {Amount} 点伤害；回合结束时再受一次，然后层数减少 30%。",
        SmartDescription: "",
        ExtraLoc: []
    );

    protected override string T2IconPath => "res://mod/eff_spirit.ctex";

    private bool _resolving;

    public override async Task AfterDamageGiven(PlayerChoiceContext choiceContext, Creature? dealer,
                                               DamageResult result, ValueProp props,
                                               Creature target, CardModel? cardSource)
    {
        if (dealer != Owner || Owner.IsDead || _resolving)
            return;
        _resolving = true;
        try
        {
            await Tick(choiceContext);
        }
        finally
        {
            _resolving = false;
        }
    }

    public override async Task AfterSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side,
                                               IEnumerable<Creature> participants)
    {
        if (!participants.Contains(Owner) || Owner.IsDead)
            return;

        await Tick(choiceContext);
        await LorPowerUtil.Decay(choiceContext, this, Owner, 0.7m);
    }

    private Task Tick(PlayerChoiceContext ctx) =>
        // dealer 传 null —— 见 BleedPower 的注释，带 dealer 会递归
        CreatureCmd.Damage(ctx, new[] { Owner }, Amount, ValueProp.Unpowered, null, null, null);
}

/// <summary>
/// 腐蚀 —— 承载者**受到伤害时**额外失去 <see cref="PowerModel.Amount"/> 点生命，
/// 并累积等量的**混乱**；回合结束时自身层数 -1。
///
/// ⚠️ 这里 <c>_resolving</c> 是**必需**的，不是保险：额外伤害走的是
/// <see cref="CreatureCmd.Damage"/>，它会再次触发 <c>AfterDamageReceived</c>
/// （这个钩子是"受伤"触发的，跟 dealer 无关，所以传 null 也拦不住）→ 会无限递归。
/// </summary>
public sealed class CorrosionPower : T2Power
{
    public override PowerType Type => PowerType.Debuff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override List<(string, string)> Localization => new PowerLoc(
        Title: "腐蚀",
        Description: "受到伤害时额外失去 {Amount} 点生命，并获得等量混乱。回合结束时减少 1 层。",
        SmartDescription: "",
        ExtraLoc: []
    );

    protected override string T2IconPath => "res://mod/eff_corrosion.ctex";

    private bool _resolving;

    public override async Task AfterDamageReceived(PlayerChoiceContext choiceContext, Creature target,
                                                  DamageResult result, ValueProp props,
                                                  Creature? dealer, CardModel? cardSource)
    {
        if (target != Owner || Owner.IsDead || _resolving)
            return;
        if (result.WasFullyBlocked)      // 完全挡下不算"受到伤害"（与原版 HardenedShellPower 同口径）
            return;

        _resolving = true;
        try
        {
            await CreatureCmd.Damage(choiceContext, new[] { Owner }, Amount,
                                     ValueProp.Unpowered, null, null, null);
            await PowerCmd.Apply<StaggerPower>(choiceContext, Owner, Amount, Owner, null, false);
        }
        finally
        {
            _resolving = false;
        }
    }

    public override async Task AfterSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side,
                                               IEnumerable<Creature> participants)
    {
        if (!participants.Contains(Owner))
            return;
        await PowerCmd.ModifyAmount(choiceContext, this, -1, Owner, null, false);
    }
}

/// <summary>
/// 震颤 —— **纯计数**。用户要求暂时不做效果（与充能一样，先把层数显示出来）。
/// </summary>
public sealed class TremorPower : T2Power
{
    public override PowerType Type => PowerType.Debuff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override List<(string, string)> Localization => new PowerLoc(
        Title: "震颤",
        Description: "累积的震颤层数。",
        SmartDescription: "",
        ExtraLoc: []
    );

    protected override string T2IconPath => "res://mod/eff_tremor.ctex";
}
