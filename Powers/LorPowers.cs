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
// 书页通过 PageCombat 施加和消耗这些状态。状态自己的战斗钩子处理触发和衰减。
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
/// 守护 —— 每层使每次受到的伤害减少 1 点，计算伤害时保留层数。
/// 持续到持有者下回合开始，涵盖期间所有敌人的行动与每一段伤害。
/// </summary>
public sealed class GuardPower : T2Power
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override List<(string, string)> Localization => new PowerLoc(
        Title: "守护",
        Description: "每层使每次受到的伤害减少 1 点，持续到持有者下回合开始。",
        SmartDescription: "每次受到的伤害减少 {Amount} 点，持续到持有者下回合开始。",
        ExtraLoc: []
    );

    protected override string T2IconPath => "res://mod/eff_guard.ctex";

    /// <summary>返回值是「加多少」——减伤就是负数。</summary>
    public override decimal ModifyDamageAdditive(Creature? target, decimal amount, ValueProp props,
                                                Creature? dealer, CardModel? cardSource, CardPlay? cardPlay)
    {
        return target == Owner ? -Amount : 0m;
    }

    public override Task BeforeSideTurnStart(PlayerChoiceContext choiceContext, CombatSide side,
                                             IReadOnlyList<Creature> participants, ICombatState combatState)
    {
        // 只有持有者实际参加的回合才清除，兼容多人战斗中的单人额外回合。
        return participants.Contains(Owner) ? PowerCmd.Remove(this) : Task.CompletedTask;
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
        Description: "每段对敌方的攻击结算后，自身受到 {Amount} 点无视格挡伤害。随后保留 70% 流血，向下取整且至少减少 1 层。血欲可阻止衰减。",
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
        if (dealer != Owner || Owner.IsDead || _resolving || !props.IsPoweredAttack() || target.Side == Owner.Side)
            return;

        _resolving = true;
        try
        {
            if (!Owner.HasPower<LibraryLongArmPower>())
                await CreatureCmd.Damage(choiceContext, new[] { Owner }, Amount,
                                         ValueProp.Unpowered | ValueProp.Unblockable, null, null, null);
            if (!Owner.HasPower<LibraryBleedLockPower>())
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
        Description: "持有者回合结束时受到 {Amount} 点可被格挡的伤害。然后烧伤减半，向下取整。",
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
        if (!Owner.HasPower<LibraryLongArmPower>())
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
        Description: "通常每层使受到的伤害提高 10%，最多 9 层。持有者回合结束时减少 1 层。此烟气状态首次达到 9 层时，获得 1 临时力量。",
        SmartDescription: "",
        ExtraLoc: []
    );

    protected override string T2IconPath => "res://mod/eff_smoke.ctex";
    private int SmokeRate => Owner.GetPower<KeyPageStatusPower>()?.SmokeRate ?? 0;
    internal override string LiveDetails => (SmokeRate > 0
        ? $"烟气缭绕 · 当前攻击伤害提高 {Math.Min(Amount * SmokeRate, 25)}%。"
        : $"当前受到的伤害提高 {Math.Min(Amount, MaxStacks) * 10}%。") +
        (_grantedStrength ? "这次烟气已给过临时力量。" : "这次烟气尚未给过临时力量。");

    public override decimal ModifyDamageMultiplicative(Creature? target, decimal amount, ValueProp props,
                                                       Creature? dealer, CardModel? cardSource, CardPlay? cardPlay)
    {
        if (target != Owner || SmokeRate > 0)
            return 1m;
        return 1m + 0.10m * Math.Min(Amount, MaxStacks);
    }

    public override async Task AfterPowerAmountChanged(PlayerChoiceContext choiceContext, PowerModel power,
                                                      decimal amount, Creature? applier, CardModel? cardSource)
    {
        if (power != this || amount <= 0)
            return;

        if (Amount > MaxStacks)
            await PowerCmd.ModifyAmount(choiceContext, this, MaxStacks - Amount, Owner, null);

        if (Amount >= MaxStacks && !_grantedStrength)
        {
            _grantedStrength = true;
            await PowerCmd.Apply<DirectiveStrengthPower>(choiceContext, Owner, 1, Owner, null);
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
/// 混乱 —— 累积层数；当层数 **≥ 目标的当前血量** 时，目标**眩晕**（跳过它下个回合的攻击）
/// 并清空层数。用来让玩家堆到「刚好打晕」再爆发。
///
/// 叠层或伤害降低当前生命后，都会重新比较阈值。
/// </summary>
public sealed class StaggerPower : T2Power
{
    public override PowerType Type => PowerType.Debuff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override List<(string, string)> Localization => new PowerLoc(
        Title: "混乱",
        Description: "敌人的混乱达到它当前生命值时，作废其行动并清空混乱。司书的混乱层数供书页条件计算。",
        SmartDescription: "",
        ExtraLoc: []
    );

    protected override string T2IconPath => "res://mod/eff_stagger.ctex";
    internal override string LiveDetails => Owner.Monster != null
        ? $"当前混乱 {Amount}/{Owner.CurrentHp}，还差 {Math.Max(0, Owner.CurrentHp - Amount)} 点作废行动。"
        : $"当前混乱 {Amount}，生命 {Owner.CurrentHp}。";

    public override Task AfterPowerAmountChanged(PlayerChoiceContext choiceContext, PowerModel power,
                                                decimal amount, Creature? applier, CardModel? cardSource)
        => power == this && amount > 0 ? CheckThreshold(choiceContext, applier, cardSource) : Task.CompletedTask;

    public override Task AfterCurrentHpChanged(Creature creature, decimal delta)
        => creature == Owner && delta < 0 ? CheckThreshold(new ThrowingPlayerChoiceContext(), Applier, null) : Task.CompletedTask;

    private async Task CheckThreshold(PlayerChoiceContext choiceContext, Creature? applier, CardModel? source)
    {
        if (Owner.IsDead || Owner.Monster == null || Amount < Owner.CurrentHp)
            return;

        var target = Owner;
        await PowerCmd.Remove(this);
        await T2Mod.Cards.LibraryPageTools.Stun(choiceContext, applier, target, source);
    }
}

/// <summary>
/// 充能 —— 由书页积攒和消耗的资源，上限 10 层。
/// 层数做成可见的计数器（<c>Counter</c> 会把 <c>Amount</c> 显示在图标上）。
/// </summary>
public sealed class ChargePower : T2Power
{
    public const int MaxStacks = 10;

    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override List<(string, string)> Localization => new PowerLoc(
        Title: "充能",
        Description: "已积蓄 {Amount} 点充能。带有消耗充能说明的书页会从这里扣除，普通回合切换时保留。",
        SmartDescription: "",
        ExtraLoc: []
    );

    protected override string T2IconPath => "res://mod/eff_charge.ctex";
    private int Capacity => Owner.GetPower<KeyPageStatusPower>()?.ChargeCapacity ?? MaxStacks;
    internal override string LiveDetails => $"当前 {Amount}/{Capacity} 充能。";

    public override async Task AfterPowerAmountChanged(PlayerChoiceContext choiceContext, PowerModel power,
                                                      decimal amount, Creature? applier, CardModel? cardSource)
    {
        if (power == this && amount > 0 && Amount > Capacity)
            await PowerCmd.ModifyAmount(choiceContext, this, Capacity - Amount, Owner, null);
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
        if (target != Owner || Owner.IsDead || _resolving || Owner.HasPower<LibraryLongArmPower>())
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
        Description: "当前震颤 {Amount} 层。若至少为 2 且等于施术者的速度，相关书页会触发共振。有共振调节时，达到 4 层也可共振。",
        SmartDescription: "",
        ExtraLoc: []
    );

    protected override string T2IconPath => "res://mod/eff_tremor.ctex";
}
