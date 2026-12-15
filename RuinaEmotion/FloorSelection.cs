using System.Runtime.CompilerServices;
using BaseLib.Utils;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Multiplayer.Game.Lobby;
using MegaCrit.Sts2.Core.Nodes.Screens.CharacterSelect;
using MegaCrit.Sts2.Core.Runs;
using static T2Mod.Reception.ReceptionStyle;

namespace T2Mod.Reception;

// 大厅生命周期与每一局分开。0 仅表示旧存档或尚未选择，1..10 是稳定的楼层编号。
internal static class FloorSelection
{
    internal sealed class Choice { internal int Number; }
    private static readonly ConditionalWeakTable<StartRunLobby, Choice> Selections = new();
    private static readonly ConditionalWeakTable<Player, Choice> Pending = new();
    private static readonly SavedSpireField<Player, int> Selected = new(() => 0, "RuinaEmotionFloor");

    internal static void Register() => _ = Selected.Name;
    internal static Choice In(StartRunLobby lobby) => Selections.GetOrCreateValue(lobby);
    internal static bool Known(Player player) => Selected.Get(player) is >= 1 and <= 10;
    internal static LibraryFloor For(Player player) => ReceptionCatalog.Floors[Known(player) ? Selected.Get(player) - 1 : 0];
    internal static void Set(Player player, int index)
    {
        if (Known(player) || (uint)index >= ReceptionCatalog.Floors.Length) return;
        Selected.Set(player, index + 1);
    }

    // 联机大厅的本地选择先留在界面层，等出牌阶段经同步行动写入所有客户端。
    internal static int TakePending(Player player)
    {
        if (!Pending.TryGetValue(player, out var choice)) return -1;
        Pending.Remove(player);
        return choice.Number - 1;
    }
    internal static void Submit(Player player, int index)
    {
        var command = new NetSelectPageAction { Floor = index, Page = NetSelectPageAction.SetFloor, Level = 0 };
        RunManager.Instance.ActionQueueSynchronizer.RequestEnqueue(command.ToGameAction(player));
    }

    [HarmonyPatch(typeof(StartRunLobby), nameof(StartRunLobby.GeneratePlayers))]
    private static class Begin
    {
        private static void Postfix(StartRunLobby __instance, List<Player> __result)
        {
            int number = In(__instance).Number;
            if (number is < 1 or > 10) return;
            if (__result.Count == 1) Set(__result[0], number-1);
            else if (__result.Find(p => p.NetId == __instance.NetService.NetId) is { } local)
                Pending.GetOrCreateValue(local).Number = number;
        }
    }

    [HarmonyPatch(typeof(NCharacterSelectScreen), nameof(NCharacterSelectScreen.OnSubmenuOpened))]
    private static class CharacterScreen
    {
        private static void Postfix(NCharacterSelectScreen __instance)
        {
            var screen = __instance;
            if (screen.GetNodeOrNull<Button>("RuinaFloorButton") is { } existing)
            {
                existing.Text = LabelFor(screen);
                return;
            }
            var button = ActionButton(screen, "RuinaFloorButton", LabelFor(screen), 0, 0, 304, 58,
                () => Open(screen, false), size: 22);
            void Position() => button.Position = new Vector2(screen.Size.X - 346, 108);
            screen.Resized += Position;
            Position();
        }
    }

    [HarmonyPatch(typeof(NCharacterSelectScreen), "OnEmbarkPressed")]
    private static class RequireSelection
    {
        private static bool Prefix(NCharacterSelectScreen __instance)
        {
            if (In(__instance.Lobby).Number > 0) return true;
            Open(__instance, true);
            return false;
        }
    }

    [HarmonyPatch(typeof(NCharacterSelectScreen), nameof(NCharacterSelectScreen.OnSubmenuClosed))]
    private static class Leave
    {
        private static void Prefix(NCharacterSelectScreen __instance) =>
            __instance.GetNodeOrNull<Control>("RuinaFloorPicker")?.QueueFree();
    }

    private static string LabelFor(NCharacterSelectScreen screen) => In(screen.Lobby).Number is > 0 and var number
        ? $"接待楼层  /  {ReceptionCatalog.Floors[number - 1].Name}   ›" : "选择接待楼层   ›";

    private static void Open(NCharacterSelectScreen screen, bool embark)
    {
        var lobby = screen.Lobby;
        FloorPicker.ShowPicker(screen, In(lobby).Number-1, index =>
        {
            if (screen.Lobby != lobby) return;
            In(lobby).Number = index+1;
            if (screen.GetNodeOrNull<Button>("RuinaFloorButton") is { } button) button.Text = LabelFor(screen);
            if (embark)
                AccessTools.Method(typeof(NCharacterSelectScreen), "OnEmbarkPressed").Invoke(screen, [null]);
        }, embark);
    }
}

internal sealed partial class FloorPicker : Control
{
    internal static void ShowPicker(Control host, int current, Action<int> onChosen, bool embark = false, bool combat = false)
    {
        if (host.HasNode("RuinaFloorPicker")) return;
        var root = new FloorPicker { Name = "RuinaFloorPicker", MouseFilter = MouseFilterEnum.Stop };
        host.AddChild(root);
        root.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var veil = new ColorRect { Color = new Color("06060bee"), MouseFilter = MouseFilterEnum.Stop };
        root.AddChild(veil);
        veil.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        const int width = 1580, height = 868;
        var board = Box(root, 0, 0, width, height, Ink, Rim);
        void Fit()
        {
            float s = Math.Min(root.Size.X/(width+76), root.Size.Y/(height+64));
            board.Scale = new Vector2(s, s);
            board.Position = (root.Size - new Vector2(width, height) * s) / 2;
        }
        root.Resized += Fit;
        Fit();
        Band(board, 0, 0, width, 3, Gold);
        Caption(board, "选择接待楼层", 39, 21, 750, 59, 39, Gold);
        Caption(board, "出发后楼层固定，直到本局结束。情感等级提升时，选择本层的异想体书页与 E.G.O。", 42, 83, 1260, 35, 21, Paper);
        bool done = false;
        void Dismiss()
        {
            done = true;
            root.Hide();
            root.QueueFree();
        }
        if (!combat)
        {
            var back = ActionButton(board, "ReturnToCharacters", "返回选角  ×", 1352, 35, 186, 51, Dismiss);
            back.Shortcut = new Shortcut { Events = [new InputEventKey { Keycode = Key.Escape }] };
        }
        for (int i = 0; i < 10; i++)
        {
            int index = i;
            var floor = ReceptionCatalog.Floors[i];
            var color = new Color(floor.Theme.Hue);
            var button = ActionButton(board, $"ChooseFloor{i}", "", 40 + i%5 * 303, 141 + i/5 * 322, 285, 305, () =>
            {
                if (done) return;
                Dismiss();
                onChosen(index);
            }, accent: color);
            button.AddThemeStyleboxOverride("normal", Frame(i == current ? Ink.Lerp(color, .18f) : Stock, i == current ? color : Rim, i == current ? 3 : 1));
            Art(button, floor.Pages[19], 4, 4, 277, 155);
            Band(button, 4, 155, 277, 4, color);
            Box(button, 13, 14, 54, 33, new("111115ea"), color);
            Caption(button, $"{i+1:00}", 13, 13, 54, 35, 19, color, HorizontalAlignment.Center);
            Caption(button, floor.Name, 16, 169, 251, 44, 29, color);
            Caption(button, floor.Theme.Focus, 16, 214, 256, 34, 19, Paper);
            Caption(button, i == current ? "已选择" : $"E.G.O  /  {floor.Pages[19].Card.Title}", 16, 256, 250, 32, 18, Muted);
            button.TooltipText = floor.Theme.Motto;
            button.Modulate = new Color(1,1,1,0);
            button.CreateTween().TweenProperty(button, "modulate:a", 1f, .19).SetDelay(.022*i);
            if (i == Math.Max(0, current)) button.GrabFocus();
        }
        Caption(board, "15 张异想体书页   /   5 张 E.G.O      ·      每场战斗重新积累情感，已选书页只在当场生效。", 43, 792, 1294, 48, 20, Muted);
        Caption(board, combat ? "选定后战斗   ›" : embark ? "选定后出发   ›" : "选定后返回   ›", 1290, 792, 245, 48, 20, Gold, HorizontalAlignment.Right);
    }
}
