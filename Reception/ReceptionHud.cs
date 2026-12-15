using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using static T2Mod.Reception.ReceptionStyle;

namespace T2Mod.Reception;

// 等到当前动作、拖牌和其他选择结算完才弹窗。无需在战斗行动中等待本地界面，回放和远端没有弹窗。
internal sealed partial class ReceptionHud : Control
{
    private ReceptionState _state = null!;
    private double _settled;
    private bool _waitingForFloor;
    private int _lastCoin = -1;
    private float _hp = 1;
    private float _echo = 1;
    private Label _title = null!, _health = null!, _block = null!, _summary = null!, _level = null!;
    private Tween? _loss;
    private Color Hue => new(_state.Floor.Theme.Hue);

    internal static void Attach(ReceptionState state)
    {
        if (!LocalContext.IsMe(state.Player) || state.Player.PlayerCombatState == null ||
            NCombatRoom.Instance?.Ui is not { } ui || ui.HasNode("T2ReceptionHud")) return;
        var hud = new ReceptionHud
        {
            Name = "T2ReceptionHud", _state = state, MouseFilter = MouseFilterEnum.Ignore
        };
        Place(ui, hud, 12, 165, 330, 138);
        hud._title = Caption(hud, "", 20, 5, 159, 34, 22, Paper);
        hud._health = Caption(hud, "", 152, 4, 151, 33, 20, Paper, HorizontalAlignment.Right);
        hud._block = Caption(hud, "", 197, 59, 108, 31, 17, new("99cde1"), HorizontalAlignment.Right);
        hud._level = Caption(hud, "", 19, 59, 173, 31, 18, Gold);
        hud._summary = Caption(hud, "", 19, 105, 288, 29, 16, Paper);
        var tree = hud.GetTree();
        hud.Draw += hud.DrawHud;
        tree.ProcessFrame += hud.CheckPrompt;
        var owner = state.Player.Creature;
        owner.CurrentHpChanged += hud.HealthChanged;
        owner.MaxHpChanged += hud.HealthChanged;
        owner.BlockChanged += hud.HealthChanged;
        state.Changed += hud.Refresh;
        void End(CombatRoom _) => hud.QueueFree();
        CombatManager.Instance.CombatEnded += End;
        hud.TreeExiting += () =>
        {
            tree.ProcessFrame -= hud.CheckPrompt;
            owner.CurrentHpChanged -= hud.HealthChanged;
            owner.MaxHpChanged -= hud.HealthChanged;
            owner.BlockChanged -= hud.HealthChanged;
            state.Changed -= hud.Refresh;
            CombatManager.Instance.CombatEnded -= End;
        };
        hud.Refresh();
    }

    private void HealthChanged(int before, int after) => Refresh();
    private void Refresh()
    {
        var self = _state.Player.Creature;
        _title.Text = FloorSelection.Known(_state.Player) ? _state.Floor.Name : "选择接待楼层";
        _title.AddThemeColorOverride("font_color", Hue);
        _health.Text = $"{self.CurrentHp} / {self.MaxHp}";
        _block.Text = $"格挡   {self.Block}";
        _level.Text = "情感等级   " + new[]{"0","Ⅰ","Ⅱ","Ⅲ","Ⅳ","Ⅴ"}[_state.Level];
        _summary.Text = $"正面 {_state.Positive}   负面 {_state.Negative}    " + (_state.Level == 5 ? "等级已满" :
            $"再获 {ReceptionState.Threshold[_state.Level+1]-_state.Coins} 枚升级");
        _summary.AddThemeColorOverride("font_color", _state.PromptPending ? Gold : Muted);
        float next = (float)self.CurrentHp / Math.Max(1, self.MaxHp);
        if (next != _hp)
        {
            _loss?.Kill();
            _echo = Math.Max(next, _hp);
            _hp = next;
            _loss = CreateTween();
            _loss.TweenMethod(Callable.From<float>(v => { _echo = v; QueueRedraw(); }), _echo, _hp, .38).SetDelay(.1);
        }
        if (_lastCoin >= 0 && _lastCoin != _state.Coins)
        {
            var color = _state.IsPositive(_state.Coins-1) ? Jade : Rose;
            _level.CreateTween().TweenProperty(_level, "modulate", Colors.White, .35)
                .From(new Color(color.R*2, color.G*2, color.B*2));
        }
        _lastCoin = _state.Coins;
        QueueRedraw();
    }

    private void DrawHud()
    {
        if (_state == null) return;
        var border = _state.PromptPending ? Gold : Hue;
        Vector2[] panel = [new(0,12),new(12,0),new(326,0),new(326,114),new(302,138),new(0,138)];
        DrawColoredPolygon(panel, new Color("100f13f4"));
        DrawPolyline([..panel, panel[0]], border, 1.6f, true);
        DrawLine(new(7,19), new(7,129), Hue, 4);
        void Health(float amount, Color tint)
        {
            if (amount <= 0) return;
            float right = 19 + amount * 278;
            DrawColoredPolygon([new(29,40), new(right+10,40), new(right,55), new(19,55)], tint);
        }
        Health(1,new("41232b"));
        Health(_echo,new("f5bd82"));
        Health(_hp,new("b9333b"));
        DrawLine(new(27,42), new(27+_hp*278,42), new("f96859"),2);
        int x = 27;
        for (int i = 0; i < ReceptionState.Threshold[^1]; i++)
        {
            if (i != 0 && ReceptionState.Threshold.Contains(i)) x += 10;
            Color color = i < _state.Coins ? (_state.IsPositive(i) ? Jade : Rose) : new("443e48");
            DrawColoredPolygon([new(x-8,97),new(x,90),new(x+8,97),new(x,104)], color);
            if (i < _state.Coins) DrawLine(new(x-4,96),new(x,93),Paper,1.5f);
            x += 21;
        }
    }

    private bool Idle() => _state.CanAct && !RunManager.Instance.ActionExecutor.IsRunning &&
        NCombatRoom.Instance is { } room && !room.Ui.Hand.IsInCardSelection && !room.Ui.Hand.InCardPlay &&
        NOverlayStack.Instance?.Peek() == null && ActiveScreenContext.Instance.IsCurrent(room);

    private void CheckPrompt()
    {
        if (_state == null || IsQueuedForDeletion()) return;
        bool known = FloorSelection.Known(_state.Player);
        if ((known && !_state.PromptPending) || !Idle() || Input.IsMouseButtonPressed(MouseButton.Left))
        {
            _settled = 0;
            return;
        }
        // 使用实际帧数以外的短暂缓冲，让攻击与结算数字先显示。
        _settled += GetProcessDeltaTime() / Math.Max(1, Engine.TimeScale);
        if (_settled < .12) return;
        _settled = 0;
        if (!known)
        {
            if (_waitingForFloor) return;
            int index = FloorSelection.TakePending(_state.Player);
            if (index >= 0) FloorSelection.Submit(_state.Player, index);
            else FloorPicker.ShowPicker(NCombatRoom.Instance!.Ui, -1,
                choice => FloorSelection.Submit(_state.Player, choice), combat: true);
            _waitingForFloor = true;
            return;
        }
        var pages = _state.Offer();
        if (pages.Length != 0) NOverlayStack.Instance!.Push(new ReceptionScreen(_state, pages));
    }
}
