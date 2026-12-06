using HarmonyLib;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using T2Mod.Powers;

namespace T2Mod.Patching;

[HarmonyPatch(typeof(PowerModel), nameof(PowerModel.HoverTips), MethodType.Getter)]
internal static class PowerLiveTooltipPatch
{
    private static void Postfix(PowerModel __instance, ref IEnumerable<IHoverTip> __result)
    {
        if (__instance is not T2Power { IsMutable: true, IsVisible: true } power)
            return;
        var detail = power.LiveDetails;
        if (string.IsNullOrWhiteSpace(detail))
            return;

        var tips = __result.ToArray();
        if (tips.Length > 0 && tips[0] is HoverTip main)
        {
            tips[0] = new HoverTip(power, $"{main.Description}\n\n{detail}", isSmart: true);
            __result = tips;
        }
    }
}
