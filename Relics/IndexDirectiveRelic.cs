using System.Runtime.CompilerServices;
using BaseLib.Abstracts;
using BaseLib.Utils;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using T2Mod.Powers;

namespace T2Mod.Relics;

/// <summary>
/// 「指令」—— **食指流派的专属起始遗物**。
///
/// 效果（用户规格）：
///   1. 每回合随机指定一名敌人为「指令目标」，回合结束时解除
///   2. 你对其造成的伤害 +25%（实现在 <see cref="DirectiveTargetPower"/> 里）
///   3. 若你对其造成了伤害 → 下回合获得 1 力量、1 敏捷（每回合一次）
///   4. 击杀指令目标 → 回复 4 点体力
///   5. 每场战斗首次使用 **6 张名称不同**的卡牌时 → 获得「剑刃解放」（+1 力量、能量上限 +1）
///
/// **零 Harmony**：全部走 <c>AbstractModel</c> 的官方虚方法
/// （<c>AfterPlayerTurnStart</c> / <c>BeforeSideTurnEnd</c> / <c>AfterDamageGiven</c> /
/// <c>AfterDeath</c> / <c>AfterCardPlayed</c>）。
///
/// ⛔ 构造函数传 <c>autoAdd: false</c> 且**不带 `[Pool]`** —— 这个遗物**不进任何遗物池**，
/// 只能通过食指的 <c>StartingRelics</c> 拿到，这正是「专属」的含义。
/// </summary>
public sealed class IndexDirectiveRelic : CustomRelicModel
{
    /// <summary>
    /// ⛔ **这个构造函数是必须的，不是装饰**：`CustomRelicModel` 的构造函数在
    /// <c>autoAdd = true</c>（默认值）时会调 <c>CustomContentDictionary.AddModel(GetType())</c>，
    /// 而 `AddModel` **要求类型带 `[Pool]` 特性**，否则直接抛
    /// 「must be marked with a PoolAttribute」。
    ///
    /// 本遗物**刻意不要进任何遗物池**（只从食指的 <c>StartingRelics</c> 拿），所以既不带
    /// `[Pool]`，也必须显式传 <c>autoAdd: false</c> 来跳过自动注册。
    ///
    /// ⚠️ 2026-09-26 实机事故：这一行最初漏写了，于是走隐式默认构造 → `autoAdd = true`
    /// → `AddModel` 抛异常 → **`ModelDb.Init` 整体失败，游戏直接起不来**（启动即弹错误框）。
    /// 症状见 DEVELOPMENT_LOG §24。
    /// </summary>
    public IndexDirectiveRelic() : base(false)
    {
    }

    /// <summary>起始遗物稀有度（流派专属，开局自带）。</summary>
    public override RelicRarity Rarity => RelicRarity.Starter;

    /// <summary>
    /// 在遗物图标上显示**数字角标** —— 引擎自带能力（原版 `HappyFlower` 就是用它显示「还差几回合」）。
    /// 配合 <see cref="DisplayAmount"/> 与 <see cref="InvokeDisplayAmountChanged"/> 使用；
    /// UI 侧见 `NRelicInventoryHolder` 的 `%AmountLabel`。
    /// </summary>
    public override bool ShowCounter => true;

    /// <summary>
    /// 角标数字 = 本场战斗已打出的**不同名**卡牌数，封顶在门槛值（读作「离剑刃解放还差多少」）。
    ///
    /// ⚠️ 必须**防御性**取值：本属性会被 UI 在**任意时刻**读取，
    /// 包括遗物尚未被某个玩家持有（图鉴、选人界面）的情况 ——
    /// 那时既没有 `Owner` 也没有战斗，直接取会抛异常。
    /// 所以先判 <see cref="AbstractModel.IsMutable"/>（规范实例不是可变实例）再兜异常。
    /// </summary>
    public override int DisplayAmount
    {
        get
        {
            try
            {
                if (!IsMutable)
                    return 0;

                var state = StateOf(Owner?.Creature?.CombatState);
                var count = state?.PlayedIds.Count ?? 0;
                return count > LiberationThreshold ? LiberationThreshold : count;
            }
            catch
            {
                return 0;
            }
        }
    }

    /// <summary>
    /// ⛔ 描述文本里**不能出现被两个 `+` 包起来的片段**（也不能是两个 `-`）。
    ///
    /// BaseLib 的 `SimpleLoc.UpgradeSwapRegex` 会把 `+…+` 当作「升级前后对照」的简写，
    /// 重写成 `{IfUpgraded:show:…|…}`；而 `IfUpgraded` 是**卡牌专属**的动态变量
    /// （`CardModel.cs:1378` 才注入），遗物/能力都没有它 → 格式化时抛
    /// 「No source extension could handle the selector named "IfUpgraded"」，
    /// 描述在界面上显示成原始的 `{IfUpgraded:…}` 字样。
    ///
    /// 2026-09-26 踩到：原文写的「`+1 力量、能量上限 +1`」正好是两个 `+`。
    /// 现改为「各提高 1」——**写成「提高 N」而不是「+N」**即可绕开。
    /// （另一种写法是用转义 `/+`，`SimpleLoc` 最后会把 `/+` 还原成 `+`，但更容易再次踩坑。）
    /// </summary>
    public override List<(string, string)> Localization => new RelicLoc(
        "指令",
        "#每回合开始时，随机指定一名敌人为「指令目标」：你对其造成的伤害提高 25%，回合结束时解除。\n" +
        "若你对指令目标造成了伤害，下回合获得 1 点力量与 1 点敏捷（每回合一次）。\n" +
        "击杀指令目标时，回复 4 点体力。\n" +
        "每场战斗首次使用 6 张名称不同的卡牌时，获得「剑刃解放」：力量与能量上限各提高 1。\n" +
        "本场战斗已打出的不同名卡牌：{PlayedNames}",
        "一切皆有指令。只需读，然后执行。"
    );

    /// <summary>
    /// 动态变量 —— 只有一个字符串变量，用来在遗物说明里列出本场战斗已打出的卡名。
    ///
    /// ⚠️ 这里是 <see cref="StringVar"/>（字符串型动态变量），不是普通的数值型 `DynamicVar`。
    /// 它在说明文本里用 `{PlayedNames}` 引用（变量名必须与构造时传的名字一致）。
    /// 值在 <see cref="AfterCardPlayed"/> 里更新，**说明文本是每次悬停时重新读取的**，
    /// 所以不需要额外的刷新通知。
    /// </summary>
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new StringVar(PlayedNamesKey, NoNamesText),
    };

    // 遗物图标（.pck 内的 .ctex）。用图书馆的「标记」图标 —— 遗物每回合做的就是标记指令目标。
    public override string PackedIconPath => "res://mod/relic_directive.ctex";
    protected override string BigIconPath => "res://mod/relic_directive.ctex";
    protected override string PackedIconOutlinePath => "res://mod/relic_directive.ctex";

    /// <summary>「剑刃解放」的触发门槛：本场战斗用过的**不同名**卡牌数。</summary>
    private const int LiberationThreshold = 6;

    /// <summary>击杀指令目标的回复量。</summary>
    private const int KillHeal = 4;

    /// <summary>动态变量名：本场战斗已打出的卡名（说明文本里写 <c>{PlayedNames}</c>）。</summary>
    private const string PlayedNamesKey = "PlayedNames";

    /// <summary>还没打出任何卡时的占位文字（免得说明里只留一个冒号）。</summary>
    private const string NoNamesText = "（尚无）";

    /// <summary>
    /// 每场战斗的状态。
    ///
    /// 用 <see cref="ConditionalWeakTable{TKey,TValue}"/> **以战斗实例作弱键**：
    /// 战斗结束被 GC 后自动回收（不会内存泄漏），且**新战斗天然拿到全新状态** ——
    /// 于是完全不需要写「战斗开始时重置」的逻辑。
    /// （本项目既有的同一套路见 <c>ContinuousSlashCard.MaxSeenPerTurn</c>。）
    /// </summary>
    private sealed class State
    {
        /// <summary>本回合被指定的指令目标。</summary>
        public Creature? Marked;

        /// <summary>本回合对指令目标造成过伤害 → 下回合开始时发放力量/敏捷。</summary>
        public bool RewardPending;

        /// <summary>本场战斗用过的不同名卡牌（用 ModelId 判重，等于「名称不同」）。</summary>
        public readonly HashSet<ModelId> PlayedIds = new();

        /// <summary>与 <see cref="PlayedIds"/> 同步的**显示名**，保持打出顺序，供遗物说明列出。</summary>
        public readonly List<string> PlayedNames = new();

        /// <summary>本场战斗是否已经给过「剑刃解放」（每场战斗一次）。</summary>
        public bool LiberationGranted;
    }

    private static readonly ConditionalWeakTable<ICombatState, State> States = new();

    private static State? StateOf(ICombatState? combatState)
        => combatState == null ? null : States.GetOrCreateValue(combatState);

    /// <summary>
    /// 玩家回合开始：**先结算上回合的奖励**，再**重新指定指令目标**。
    /// （顺序要紧：奖励是「上一回合打中过」的结果，标记则是本回合的新目标。）
    /// </summary>
    public override async Task AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)
    {
        if (player != Owner)
            return;

        var combatState = player.Creature.CombatState;
        var state = StateOf(combatState);
        if (state == null)
            return;

        // 1) 上回合对指令目标造成过伤害 → 本回合获得临时力量/敏捷（只持续本回合）
        if (state.RewardPending)
        {
            state.RewardPending = false;
            await PowerCmd.Apply<DirectiveStrengthPower>(choiceContext, player.Creature, 1, player.Creature, null, false);
            await PowerCmd.Apply<DirectiveDexterityPower>(choiceContext, player.Creature, 1, player.Creature, null, false);
        }

        // 2) 尚未解禁 → 挂上「未解禁」提示状态（玩家看到它就知道三张受限牌为什么打不出去）。
        //    ⚠️ 必须放在下面「指定指令目标」的提前 return **之前**，否则那些 return 会跳过它。
        if (!state.LiberationGranted && !player.Creature.HasPower<BladeLiberationPower>())
            await PowerCmd.Apply<IndexLockedPower>(choiceContext, player.Creature, 1, player.Creature, null, false);

        // 3) 随机指定一名指令目标
        var enemies = combatState?.HittableEnemies;
        if (enemies == null || enemies.Count == 0)
            return;

        var target = Owner.RunState.Rng.CombatTargets.NextItem(enemies);
        if (target == null)
            return;

        state.Marked = target;
        await PowerCmd.Apply<DirectiveTargetPower>(choiceContext, target, 1, player.Creature, null, false);
    }

    /// <summary>玩家回合结束：解除「指令目标」（规格里的「回合结束时解除」）。</summary>
    public override async Task BeforeSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side,
                                                IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player)
            return;

        var state = StateOf(Owner.Creature.CombatState);
        var marked = state?.Marked;
        if (marked == null)
            return;

        if (marked.HasPower<DirectiveTargetPower>())
            await PowerCmd.Remove<DirectiveTargetPower>(marked);

        state!.Marked = null;
    }

    /// <summary>
    /// 对指令目标造成伤害 → 记下「下回合发奖」。
    /// 用 bool 记账，所以「每回合一次」天然成立（重复造成伤害不会叠加）。
    /// </summary>
    public override Task AfterDamageGiven(PlayerChoiceContext choiceContext, Creature? dealer, DamageResult result,
                                         ValueProp props, Creature target, CardModel? cardSource)
    {
        if (dealer != Owner.Creature)
            return Task.CompletedTask;
        if (!target.HasPower<DirectiveTargetPower>())
            return Task.CompletedTask;

        var state = StateOf(Owner.Creature.CombatState);
        if (state != null)
            state.RewardPending = true;

        return Task.CompletedTask;
    }

    /// <summary>击杀指令目标 → 回复 4 点体力。</summary>
    public override async Task AfterDeath(PlayerChoiceContext choiceContext, Creature creature, CardModel? source,
                                         bool wasRemovalPrevented, float deathAnimLength)
    {
        if (wasRemovalPrevented)
            return;

        var state = StateOf(creature.CombatState);
        // 用「是不是当前被指定的那个」判断，比查它身上还有没有 Power 更可靠
        // （死亡结算时该 Power 可能已经被清掉了）
        if (state?.Marked != creature)
            return;

        state.Marked = null;
        await CreatureCmd.Heal(Owner.Creature, KillHeal, true);
    }

    /// <summary>
    /// 统计本场战斗用过的**不同名**卡牌；首次达到 6 张时给出「剑刃解放」。
    /// 判重用的是卡牌的 <c>ModelId</c> —— 同名卡的不同副本 Id 相同，正是「名称不同」的口径。
    ///
    /// 同时维护遗物的两个显示：
    ///   * 图标**角标**（<see cref="DisplayAmount"/>）→ 需要发 <c>DisplayAmountChanged</c> 才会刷新；
    ///   * 说明里的卡名清单（`{PlayedNames}` 动态变量）→ 悬停时重新读取，不用通知。
    /// ⚠️ 达到门槛**之后仍然继续记账**：角标封顶在 6，但说明里的卡名清单要继续更新。
    /// </summary>
    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        var owner = Owner;
        if (owner == null || cardPlay.Card.Owner != owner)
            return;

        var creature = owner.Creature;
        var state = StateOf(creature.CombatState);
        if (state == null)
            return;

        if (state.PlayedIds.Add(cardPlay.Card.Id))
        {
            state.PlayedNames.Add(CardDisplayName(cardPlay.Card));
            UpdatePlayedNamesText(state);
            InvokeDisplayAmountChanged();
        }

        if (state.LiberationGranted || state.PlayedIds.Count < LiberationThreshold)
            return;

        state.LiberationGranted = true;

        // 解禁了 → 移除「未解禁」提示
        await PowerCmd.Remove<IndexLockedPower>(creature);

        // 剑刃解放：能力本身给「能量上限 +1」，另在此处一并给 +1 力量
        await PowerCmd.Apply<BladeLiberationPower>(choiceContext, creature, 1, creature, null, false);
        await PowerCmd.Apply<StrengthPower>(choiceContext, creature, 1, creature, null, false);
    }

    /// <summary>
    /// 战斗开始时把说明里的卡名清单清空（角标由 <see cref="State"/> 自动归零 ——
    /// 状态以战斗实例为键，新战斗天然是新状态）。
    /// </summary>
    public override Task BeforeCombatStart()
    {
        try
        {
            if (IsMutable && DynamicVars[PlayedNamesKey] is StringVar sv)
                sv.StringValue = NoNamesText;
        }
        catch
        {
            // 显示层的事，绝不影响战斗
        }

        return Task.CompletedTask;
    }

    /// <summary>把本场已打出的卡名写进遗物的动态变量（说明文本里的 <c>{PlayedNames}</c>）。</summary>
    private void UpdatePlayedNamesText(State state)
    {
        try
        {
            if (!IsMutable)
                return;
            if (DynamicVars[PlayedNamesKey] is not StringVar sv)
                return;

            sv.StringValue = state.PlayedNames.Count == 0
                ? NoNamesText
                : string.Join("、", state.PlayedNames);
        }
        catch
        {
            // 显示层的事，绝不影响战斗
        }
    }

    /// <summary>取卡牌的显示名；取不到就退回 ModelId 的条目名（绝不抛）。</summary>
    private static string CardDisplayName(CardModel card)
    {
        try
        {
            return card.TitleLocString.GetFormattedText();
        }
        catch
        {
            try
            {
                return card.Id.Entry;
            }
            catch
            {
                return "?";
            }
        }
    }
}
