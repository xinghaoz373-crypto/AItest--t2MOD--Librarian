using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Ancients;
using MegaCrit.Sts2.Core.Models.Events;
using T2Mod.Characters;

namespace T2Mod.Patching;

[HarmonyPatch(typeof(TheArchitect), "WinRun")]
internal static class LibrarianArchitectPatch
{
    private static readonly AccessTools.FieldRef<TheArchitect, AncientDialogue?> Dialogue =
        AccessTools.FieldRefAccess<TheArchitect, AncientDialogue?>("_dialogue");

    private static void Prefix(TheArchitect __instance)
    {
        if (__instance.Owner?.Character is LibrarianFactionBase or LibrarianCharacter && Dialogue(__instance) == null)
            Dialogue(__instance) = new AncientDialogue("") { EndAttackers = ArchitectAttackers.None };
    }
}
