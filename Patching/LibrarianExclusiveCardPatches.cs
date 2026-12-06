using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Factories;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;
using T2Mod.Cards;

namespace T2Mod.Patching;

// 普通奖励走司书池。这些边界也要过滤，以覆盖棱镜、跨职业药剂和混合牌池。
[HarmonyPatch(typeof(CardCreationOptions), nameof(CardCreationOptions.GetPossibleCards))]
internal static class LibrarianExclusiveRewardPatch
{
    private static void Postfix(Player player, ref IEnumerable<CardModel> __result) =>
        __result = LibrarianExclusiveCards.AvailableTo(player, __result);
}

[HarmonyPatch(typeof(Hook), nameof(Hook.ModifyMerchantCardPool))]
internal static class LibrarianExclusiveMerchantPatch
{
    private static void Postfix(Player player, ref IEnumerable<CardModel> __result) =>
        __result = LibrarianExclusiveCards.AvailableTo(player, __result);
}

[HarmonyPatch]
internal static class LibrarianExclusiveCombatGenerationPatch
{
    private static IEnumerable<MethodBase> TargetMethods() =>
    [
        AccessTools.Method(typeof(CardFactory), nameof(CardFactory.GetDistinctForCombat)),
        AccessTools.Method(typeof(CardFactory), nameof(CardFactory.GetForCombat))
    ];

    private static void Prefix(Player player, ref IEnumerable<CardModel> cards) =>
        cards = LibrarianExclusiveCards.AvailableTo(player, cards);
}

[HarmonyPatch(typeof(CardFactory), "GetFilteredTransformationOptions")]
internal static class LibrarianExclusiveTransformationPatch
{
    private static void Prefix(CardModel original, ref IEnumerable<CardModel> originalOptions) =>
        originalOptions = LibrarianExclusiveCards.AvailableTo(original.Owner, originalOptions);
}
