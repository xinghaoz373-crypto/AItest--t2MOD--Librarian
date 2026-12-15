using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using static T2Mod.Reception.ReceptionStyle;

namespace T2Mod.Reception;

// 战斗中只有待选书页。命中区不随书页摆动，鼠标在边缘停留时不会反复进出。
internal sealed partial class ReceptionScreen : Control, IOverlayScreen
{
    private readonly ReceptionState _state;
    private readonly int _level;
    private readonly Control _spread;
    private readonly ColorRect _veil;
    private readonly Button[] _targets;
    private readonly FloatingPage[] _faces;
    private bool _closed, _submitted;
    private const int Spacing = 484;

    public bool UseSharedBackstop => false;
    public NetScreenType ScreenType => NetScreenType.SimpleCardsView;
    public Control DefaultFocusedControl => _targets[_targets.Length / 2];

    internal ReceptionScreen(ReceptionState state, ShelfPage[] pages)
    {
        _state = state;
        _level = state.CanUseEgo ? state.NextEgo : state.Next;
        Name = "T2ReceptionScreen";
        MouseFilter = MouseFilterEnum.Stop;
        _veil = Band(this, 0, 0, 0, 0, new Color("08080ec7"));
        _veil.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _spread = Place(this, new Control { MouseFilter = MouseFilterEnum.Ignore }, 0, 0,
            (pages.Length - 1) * Spacing + FloatingPage.Width, FloatingPage.Height);
        _targets = new Button[pages.Length];
        _faces = new FloatingPage[pages.Length];
        for (int i = 0; i < pages.Length; i++)
        {
            int slot = i;
            var page = pages[i];
            int index = Array.IndexOf(state.Floor.Pages, page);
            var button = _targets[i] = Place(_spread, new Button
            {
                Name = $"Choose{index}", Flat = true, MouseDefaultCursorShape = CursorShape.PointingHand,
                Shortcut = new Shortcut { Events = [new InputEventKey { Keycode = Key.Key1 + i }] },
                ShortcutInTooltip = false
            }, i * Spacing, 0, FloatingPage.Width, FloatingPage.Height);
            foreach (var key in new[]{"normal", "hover", "pressed", "focus", "disabled"})
                button.AddThemeStyleboxOverride(key, new StyleBoxEmpty());
            var face = _faces[i] = new FloatingPage(page);
            button.AddChild(face);
            button.MouseEntered += () => face.Lift(true);
            button.MouseExited += () => face.Lift(false);
            button.FocusEntered += () => face.Lift(true);
            button.FocusExited += () => face.Lift(false);
            button.ButtonDown += () => face.Lift(true, pressed: true);
            button.ButtonUp += () => face.Lift(button.IsHovered() || button.HasFocus());
            button.Pressed += () => Submit(slot, page);
        }
        Resized += Arrange;
    }

    public void AfterOverlayOpened()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Arrange();
        CombatManager.Instance.CombatEnded += End;
        TreeExiting += Detach;
        _veil.Modulate = Colors.Transparent;
        CreateTween().TweenProperty(_veil, "modulate", Colors.White, .21);
        for (int i = 0; i < _faces.Length; i++)
        {
            var button = _targets[i];
            button.FocusNeighborLeft = button.GetPathTo(_targets[(i+_targets.Length-1)%_targets.Length]);
            button.FocusNeighborRight = button.GetPathTo(_targets[(i+1)%_targets.Length]);
            button.FocusNeighborTop = button.FocusNeighborBottom = new NodePath(".");
            _faces[i].Reveal(i);
        }
    }

    private void Arrange()
    {
        float scale = Math.Min(Size.X / (_spread.Size.X + 330), Size.Y / (_spread.Size.Y + 312));
        if (scale <= 0) return;
        _spread.Scale = Vector2.One * scale;
        _spread.Position = (Size - _spread.Size * scale) / 2;
    }

    public void AfterOverlayClosed()
    {
        _closed = true;
        Detach();
        QueueFree();
    }

    public void AfterOverlayShown() => Visible = true;
    public void AfterOverlayHidden() => Visible = false;
    private void Detach() => CombatManager.Instance.CombatEnded -= End;
    private void End(CombatRoom _) => Close();
    private void Close()
    {
        if (!_closed) NOverlayStack.Instance?.Remove(this);
    }

    private void Submit(int slot, ShelfPage page)
    {
        if (_closed || _submitted || !_state.CanAct || !ActiveScreenContext.Instance.IsCurrent(this) ||
            !_state.CanChoose(_state.Floor, page, _level)) return;
        _submitted = true;
        var request = new NetSelectPageAction
        {
            Floor = _state.Floor.Index, Page = Array.IndexOf(_state.Floor.Pages, page), Level = _level
        };
        for (int i = 0; i < _faces.Length; i++)
        {
            _faces[i].Dismiss(i == slot, i-slot);
            _targets[i].Disabled = true;
        }
        var fade = CreateTween();
        fade.TweenProperty(_veil, "modulate:a", 0f, .16).SetDelay(.12);
        fade.TweenCallback(Callable.From(() =>
        {
            if (_closed) return;
            Close();
            if (_state.CanAct)
                RunManager.Instance.ActionQueueSynchronizer.RequestEnqueue(request.ToGameAction(_state.Player));
        }));
    }
}
