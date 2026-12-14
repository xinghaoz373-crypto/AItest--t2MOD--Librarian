using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using T2Mod.Powers;
using static T2Mod.Reception.ReceptionStyle;

namespace T2Mod.Reception;

internal static class ReceptionHud
{
    private const string HudName = "T2ReceptionHud";

    internal static void Attach(ReceptionState state)
    {
        if (!LocalContext.IsMe(state.Player) || state.Player.PlayerCombatState is not { } combat ||
            NCombatRoom.Instance?.Ui is not { } ui || ui.HasNode(HudName)) return;

        var button = ActionButton(ui, HudName, "", 30, 166, 264, 80, () => Open(state));
        var title = Caption(button, "", 16, 8, 230, 31, 22, Gold);
        var line = Caption(button, "", 16, 38, 231, 27, 17, Paper);
        var coins = new ColorRect[20];
        for (int i = 0; i < coins.Length; i++)
            coins[i] = Band(button, 16 + i * 11 + i / 4 * 4, 67, 9, 4, Muted);
        int last = -1;
        void Refresh()
        {
            button.Disabled = combat.Phase != PlayerTurnPhase.Play || !state.CanAct;
            bool ready = state.Unclaimed > 0 || state.CanUseEgo;
            var color = state.Floor == null ? Gold : new Color(state.Floor.Theme.Hue);
            title.Text = $"{state.Floor?.Name ?? "楼层接待"}   /   情感 {state.Level}";
            line.Text = ready ? (state.Unclaimed > 0 ? $"可借 {state.Unclaimed} 张" : "") +
                (state.CanUseEgo ? "   E.G.O 可借" : "") + "   ›" :
                state.Level == 5 ? "本场编录已满   ›" : $"再获 {4 - state.Coins % 4} 枚升级   ·   查阅";
            line.AddThemeColorOverride("font_color", ready ? Gold : Paper);
            title.AddThemeColorOverride("font_color", color);
            button.AddThemeStyleboxOverride("normal", Frame(new("16151bf2"), ready ? Gold : Rim, ready ? 2 : 1));
            for (int i = 0; i < coins.Length; i++)
                coins[i].Color = i >= state.Coins ? new("514e54") : i % 4 < state.Earned(i / 4 + 1) -
                    state.Reds(i / 4 + 1) ? Jade : Rose;
            if (last != state.Level && last >= 0 && ready)
            {
                button.CreateTween().TweenProperty(button, "modulate", Colors.White, 0.55)
                    .From(new Color(1.7f, 1.45f, 1.05f)).SetEase(Tween.EaseType.Out);
            }
            last = state.Level;
        }
        void End(CombatRoom _) => button.QueueFree();
        combat.PlayerTurnPhaseChanged += Refresh;
        state.Changed += Refresh;
        CombatManager.Instance.CombatEnded += End;
        button.TreeExiting += () =>
        {
            combat.PlayerTurnPhaseChanged -= Refresh;
            state.Changed -= Refresh;
            CombatManager.Instance.CombatEnded -= End;
        };
        Refresh();
    }

    internal static void Open(ReceptionState state)
    {
        if (!LocalContext.IsMe(state.Player) || !state.CanAct || NCombatRoom.Instance is not { } room ||
            room.Ui.Hand.IsInCardSelection || RunManager.Instance.ActionExecutor.IsRunning ||
            NOverlayStack.Instance is not { } stack || stack.Peek() != null ||
            !ActiveScreenContext.Instance.IsCurrent(room)) return;
        room.Ui.Hand.CancelAllCardPlay();
        stack.Push(new ReceptionScreen(state));
    }
}

[HarmonyPatch(typeof(NPower), nameof(NPower._Ready))]
internal static class ReceptionPowerClickPatch
{
    private static void Postfix(NPower __instance)
    {
        if (__instance.Model is not (LibrarianCombatRulesPower or PageEmotionPower)) return;
        __instance.GuiInput += input =>
        {
            if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false } &&
                __instance.Model.Owner.GetPower<LibrarianCombatRulesPower>() is { } rules)
                ReceptionHud.Open(rules.Reception);
        };
    }
}
