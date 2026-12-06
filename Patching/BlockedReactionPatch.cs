using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Logging;
using T2Mod.Characters;

namespace T2Mod.Patching;

/// <summary>
/// 被攻击但**没掉血**时随机播「闪避 / 招架」。
///
/// 为什么需要补这一刀，而不是直接换个触发名：
/// 游戏在 <c>CreatureCmd.Damage</c> 里是这么写的 ——
/// <code>
/// if (damage &gt; 0)                       // damage 是**未被格挡**的部分
///     hitTriggers.Add(TriggerAnim(receiver, "Hit", 0f));
/// </code>
/// 也就是说**被完全挡下时游戏压根不发 <c>Hit</c>**，玩家那边什么都不会播。
/// 所以这不是"把受击动画换成闪避"，而是"补一个游戏没给的事件"。
///
/// 为什么挂在 <c>Creature.LoseHpInternal</c>：
/// 它的返回值 <c>HpLossResult.hpLost = currentHp - CurrentHp</c>
/// 就是**实际掉的血**（已经过格挡结算和上下限钳制），比自己去猜"挡没挡住"精确。
/// 掉血为 0 ⇒ 这一下被挡下或闪开了。
/// 同一条路径上游戏自己算的 <c>WasFullyBlocked</c> 只是它的一个判定，
/// 用实际掉血量反而更宽松也更准。
///
/// ⚠️ 一个刻意的取舍：它是按「**本次伤害实际掉血为 0**」触发的，
/// 不限于"敌人攻击"——中毒、能力之类的 0 伤害来源同样会触发。
/// 想收窄成"只对敌人攻击生效"的话，在下面加判断 dealer 的来源即可。
/// </summary>
internal static class IndexReactionVariants
{
    public const string DodgeTrigger = "Dodge";
    public const string GuardTrigger = "Guard";

    // 注意：这里**不**复用 SpineVariant —— 它按 animator 实例记「上次选了什么」，
    // 而玩家节点拿不到 animator（见下方 Next()）。玩家是单例，静态字段就够了。
}

[HarmonyPatch(typeof(Creature), nameof(Creature.LoseHpInternal))]
internal static class BlockedReactionPatch
{
    private static void Postfix(Creature __instance, bool dryRun, HpLossResult __result)
    {
        if (dryRun || !__instance.IsPlayer) return;
        if (__result.hpLost > 0) return;      // 真掉血了 → 走正常的受击流程

        // 作用域：只有我们自己的角色。其它角色/模组的 animator 没有这两个触发名，
        // 发过去也只是 CallTrigger 返回 null 什么都不会发生，但显式判断更清楚。
        if (__instance.Player?.Character is not LibrarianFactionBase) return;

        var node = __instance.GetCreatureNode();
        if (node == null) return;

        // 复用 animator 实例做「不连续重复」的记忆。玩家节点拿不到 animator，
        // 这里退而用「上一次的选择」静态记录 —— 只作用于玩家自己，够用。
        var pick = Next();
        node.SetAnimationTrigger(pick);
        Log.Info($"[T2Mod/Spine] 未掉血，反应动作随机到 {pick}");
    }

    // 玩家的 animator 实例从节点拿不到，所以记忆挂在静态字段上（只服务玩家一个对象）。
    private static string? _last;

    private static string Next()
    {
        var all = new[] { IndexReactionVariants.DodgeTrigger, IndexReactionVariants.GuardTrigger };
        var candidates = _last == null ? all : all.Where(t => t != _last).ToArray();
        var picked = candidates[MegaCrit.Sts2.Core.Random.Rng.Chaotic.NextInt(candidates.Length)];
        _last = picked;
        return picked;
    }
}
