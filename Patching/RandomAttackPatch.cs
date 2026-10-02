using HarmonyLib;
using MegaCrit.Sts2.Core.Animation;
using MegaCrit.Sts2.Core.Logging;

namespace T2Mod.Patching;

/// <summary>
/// 食指苦行者的三种攻击动作（斩击 / 打击 / 突刺）—— **每次攻击随机挑一个**。
///
/// 为什么不能纯靠 Spine：Spine 动画本身没有随机分支。而游戏的
/// <see cref="CreatureAnimator.SetTrigger"/> 是拿触发名去
/// <c>_anyState.CallTrigger(trigger)</c> 里**按顺序取第一个条件成立的分支**，
/// 所以「触发名 → 动画」是死的。要随机就得在**触发名进来的时候**做手脚。
///
/// 做法：我们给自己的 animator 多注册两个触发名（<c>AttackBlunt</c>/<c>AttackPierce</c>），
/// 再用这个前缀把原版的 <c>"Attack"</c> 随机改写成三者之一。
/// </summary>
internal static class IndexAttackVariants
{
    /// <summary>原版的攻击触发名。斩击沿用这个名字，省一次注册。</summary>
    public const string SlashTrigger = "Attack";
    public const string BluntTrigger = "AttackBlunt";
    public const string PierceTrigger = "AttackPierce";

    // ⚠️ 顺序有意义：最后一个触发名被当作「这是我们的 animator」的作用域标记，
    // 所以 AttackPierce 必须留在最后。
    public static readonly SpineVariant Variant =
        new(SlashTrigger, BluntTrigger, PierceTrigger);

    public static string Pick(CreatureAnimator animator) => Variant.Pick(animator);

    /// <summary>
    /// 在 <c>ModEntry</c> 里 PatchAll 之后调一次，确认补丁**真的挂上了**。
    /// 之前排查「攻击不随机」时，"补丁没挂上"和"游戏没发触发"这两种情况
    /// 在日志里长得一模一样（都是什么都没有），这一个日志就是用来区分它们的。
    /// </summary>
    public static void ReportStatus()
    {
        var mi = AccessTools.Method(typeof(CreatureAnimator), nameof(CreatureAnimator.SetTrigger));
        var info = HarmonyLib.Harmony.GetPatchInfo(mi);
        Log.Info($"[T2Mod/Spine] SetTrigger 补丁状态：prefixes={info?.Prefixes.Count ?? -1}（期望 1）");
    }
}

[HarmonyPatch(typeof(CreatureAnimator), nameof(CreatureAnimator.SetTrigger))]
internal static class RandomAttackPatch
{
    /// <summary>
    /// 把 <c>"Attack"</c> 随机改写成三种攻击之一，其余触发名原样放行。
    /// <c>ref trigger</c> 改完 <c>return true</c>，原方法会拿改过的值继续跑。
    /// </summary>
    private static bool Prefix(CreatureAnimator __instance, ref string trigger)
    {
        // HasTrigger 就是作用域判断：没注册过 AttackPierce 的 animator（敌人、原版角色）
        // 一律不动。别改成"判断是不是玩家"——那要拿 character/creature，容易出岔子。
        if (trigger == IndexAttackVariants.SlashTrigger
            && __instance.HasTrigger(IndexAttackVariants.Variant.Marker))
        {
            trigger = IndexAttackVariants.Pick(__instance);
            Log.Info($"[T2Mod/Spine] 攻击动作随机到 {trigger}");
        }
        return true;
    }
}
