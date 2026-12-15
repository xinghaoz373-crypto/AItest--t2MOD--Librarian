using Godot;
using static T2Mod.Reception.ReceptionStyle;

namespace T2Mod.Reception;

internal sealed partial class FloatingPage : Control
{
    internal const int Width = 396, Height = 570;
    private const int Mid = Width / 2;
    private readonly Control _paper;
    private readonly Color _hue;
    private readonly Label _text;
    private Tween? _lift, _float, _entry;
    private bool _leaving;
    private bool _lit;

    internal FloatingPage(ShelfPage page)
    {
        Name = "FloatingPage";
        Size = new Vector2(Width, Height);
        PivotOffset = Size / 2;
        MouseFilter = MouseFilterEnum.Ignore;
        _hue = page.Ego ? new("f1c982") : page.Breakdown ? new("f48180") : new("6ee0bc");
        _paper = Place(this, new Control { MouseFilter = MouseFilterEnum.Ignore }, 0, 0, Width, Height);
        _paper.PivotOffset = PivotOffset;
        _paper.Draw += DrawFrame;
        Art(_paper, page, 14, 34, Width-28, 211);
        string kind = !page.Ego ? page.Kind : page.FirstCost == page.Cost ? $"E.G.O   ·   {page.Cost} 费" :
            $"E.G.O   ·   {page.Cost} 费  /  首次 {page.FirstCost}";
        Caption(_paper, kind, 12, 254, Width-24, 34, 19, _hue, HorizontalAlignment.Center);
        var title = Caption(_paper, page.Card.Title, 22, 288, Width-44, 51, 31, Paper, HorizontalAlignment.Center);
        title.Name = "PageName";
        _text = new Label
        {
            Name = "PageEffect", Text = page.ChoiceText, MouseFilter = MouseFilterEnum.Ignore,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
        };
        _text.AddThemeColorOverride("font_color", new Color("f3eadf"));
        _text.AddThemeConstantOverride("line_spacing", 4);
        Place(_paper, _text, 30, 360, Width-60, 166);
    }

    private void DrawFrame()
    {
        Color ink = new("131218");
        Color line = _lit ? _hue.Lightened(.35f) : _hue;
        Vector2[] rim = [new(0,28),new(23,5),new(165,5),new(Mid,-9),new(231,5),new(Width-23,5),
            new(Width,28),new(Width,Height-24),new(Width-24,Height),new(24,Height),new(0,Height-24)];
        Vector2[] edge = [..rim,rim[0]];
        for (int i = 6; i >= 1; i--)
            _paper.DrawPolyline(edge, new Color(_lit ? _hue : Colors.Black, _lit ? .052f : .1f), i*8, true);
        _paper.DrawColoredPolygon(rim, ink);
        _paper.DrawPolyline(edge, line, _lit ? 3 : 2, true);
        _paper.DrawRect(new Rect2(13,33, Width-26,213), line.Darkened(.15f), false, 2);
        void Jewel(int x, int y, int r, Color c) =>
            _paper.DrawColoredPolygon([new(x-r,y),new(x,y-r),new(x+r,y),new(x,y+r)],c);
        Jewel(Mid,10,14,line);
        Jewel(Mid,10,10,ink);
        Jewel(Mid,10,6,line);
        for (int sign = -1; sign <= 1; sign += 2)
        {
            float X(int x) => Mid + sign*x;
            void Stroke(int y, int a, int b, float alpha) =>
                _paper.DrawLine(new(X(a),y),new(X(b),y),new Color(line,alpha),1.4f,true);
            Stroke(17,23,170,.62f);
            Stroke(349,10,144,.63f);
            Stroke(550,32,165,.55f);
            _paper.DrawPolyline([new(X(189),256),new(X(189),542),new(X(174),557),new(X(30),557)],
                new Color(line,.4f),1.2f,true);
            Jewel((int)X(149),349,3,line);
            Jewel((int)X(16),553,3,line);
        }
        Jewel(Mid,349,6,line);
        Jewel(Mid,553,8,line);
        Jewel(Mid,553,5,ink);
    }

    internal void Reveal(int slot)
    {
        var title = _paper.GetNode<Label>("PageName");
        for (int size = 31; size >= 15; size--)
        {
            title.AddThemeFontSizeOverride("font_size", size);
            if (title.GetThemeFont("font").GetStringSize(title.Text, fontSize: size).X <= title.Size.X) break;
        }
        // 保留完整数值。长 E.G.O 使用较小的字号，不需要打开详情或滚动。
        for (int size = 23; size >= 12; size--)
        {
            _text.AddThemeFontSizeOverride("font_size", size);
            if (size < 19) _text.AddThemeConstantOverride("line_spacing", 1);
            if (_text.GetMinimumSize().Y <= 170) break;
        }
        _text.Size = new Vector2(Width-60, 170);
        double delay = slot * .045;
        Position = new Vector2((1-slot)*120, 74);
        Scale = new Vector2(.31f,.89f);
        Modulate = new Color(1,1,1,0);
        RotationDegrees = (slot-1)*8;
        _entry = CreateTween().SetParallel().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        _entry.TweenProperty(this, "position", Vector2.Zero, .32).SetDelay(delay);
        _entry.TweenProperty(this, "scale", Vector2.One, .31).SetDelay(delay);
        _entry.TweenProperty(this, "rotation_degrees", 0f, .34).SetDelay(delay);
        _entry.TweenProperty(this, "modulate:a", 1f, .23).SetDelay(delay);
        _float = CreateTween().SetLoops().SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        _float.TweenProperty(_paper, "position:y", -5f, 1.32+.13*slot);
        _float.TweenProperty(_paper, "position:y", 0f, 1.45+.12*slot);
    }

    internal void Lift(bool active, bool pressed = false)
    {
        if (_leaving) return;
        _lit = active;
        _paper.QueueRedraw();
        _lift?.Kill();
        _lift = CreateTween().SetParallel().SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        float scale = pressed ? .985f : active ? 1.075f : 1f;
        _lift.TweenProperty(_paper,"scale",Vector2.One * scale, pressed ? .055 : .16);
        _lift.TweenProperty(_paper,"rotation_degrees",active ? -.85f : 0, .18);
        if (active && !pressed)
        {
            _lift.Chain().TweenProperty(_paper,"rotation_degrees",.8f,1.1);
            _lift.Chain().TweenProperty(_paper,"rotation_degrees",-.85f,1.1);
        }
    }

    internal void Dismiss(bool chosen, int distance)
    {
        _leaving = true;
        _entry?.Kill();
        _lift?.Kill();
        _float?.Kill();
        _lit = chosen;
        _paper.QueueRedraw();
        var tween = CreateTween().SetParallel().SetTrans(Tween.TransitionType.Quad);
        if (chosen)
        {
            tween.TweenProperty(this,"modulate", new Color(1.7f,1.6f,1.42f),.085);
            tween.TweenProperty(this,"scale", Vector2.One*1.08f,.09);
            tween.Chain().TweenProperty(this,"modulate:a", 0f,.18);
            tween.TweenProperty(this,"scale",new Vector2(.12f,1.12f),.18);
        }
        else
        {
            tween.TweenProperty(this,"position",new Vector2(Math.Sign(distance)*65,54),.18);
            tween.TweenProperty(this,"modulate:a",0f,.15);
            tween.TweenProperty(this,"scale",Vector2.One*.9f,.18);
        }
    }
}
