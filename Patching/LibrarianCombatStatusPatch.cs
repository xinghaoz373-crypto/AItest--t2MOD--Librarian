using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Hooks;
using T2Mod.Characters;
using T2Mod.Powers;

namespace T2Mod.Patching;

[HarmonyPatch(typeof(Hook), nameof(Hook.AfterPlayerTurnStart))]
internal static class LibrarianCombatStatusPatch
{
    private static async Task Postfix(Task __result, PlayerChoiceContext choiceContext, Player player)
    {
        await __result;
        if (player.Character is LibrarianFactionBase or LibrarianCharacter && player.Creature.IsAlive &&
            !CombatManager.Instance.IsOverOrEnding)
            await LibrarianCombatRulesPower.Show(choiceContext, player);
    }
}
