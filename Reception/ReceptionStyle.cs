using Godot;

namespace T2Mod.Reception;

internal static class ReceptionStyle
{
    internal static readonly Color Ink = new("121216");
    internal static readonly Color Stock = new("1c1c22");
    internal static readonly Color Panel = new("24232a");
    internal static readonly Color Rim = new("524940");
    internal static readonly Color Paper = new("f5ecdb");
    internal static readonly Color Muted = new("c0b6a7");
    internal static readonly Color Gold = new("eaca8e");
    internal static readonly Color Jade = new("8cd9bc");
    internal static readonly Color Rose = new("f09a91");

    internal static StyleBoxFlat Frame(Color fill, Color border, int stroke = 1)
    {
        var style = new StyleBoxFlat { BgColor = fill, BorderColor = border };
        style.SetBorderWidthAll(stroke);
        style.SetCornerRadiusAll(3);
        return style;
    }

    internal static T Place<T>(Control parent, T child, float x, float y, float w, float h) where T : Control
    {
        parent.AddChild(child);
        child.Position = new Vector2(x, y);
        child.Size = new Vector2(w, h);
        return child;
    }

    internal static Control Box(Control parent, float x, float y, float w, float h, Color fill, Color edge)
    {
        var node = new Panel { MouseFilter = Control.MouseFilterEnum.Ignore };
        node.AddThemeStyleboxOverride("panel", Frame(fill, edge));
        return Place(parent, node, x, y, w, h);
    }

    internal static ColorRect Band(Control parent, float x, float y, float w, float h, Color fill) =>
        Place(parent, new ColorRect { Color = fill, MouseFilter = Control.MouseFilterEnum.Ignore }, x, y, w, h);

    internal static Label Caption(Control parent, string text, float x, float y, float w, float h,
        int size, Color color, HorizontalAlignment align = HorizontalAlignment.Left)
    {
        var label = new Label
        {
            Text = text, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = align,
            ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color);
        return Place(parent, label, x, y, w, h);
    }

    internal static Button ActionButton(Control parent, string name, string text, float x, float y, float w, float h,
        Action click, bool selected = false, int size = 20, Color? accent = null)
    {
        var tint = accent ?? Gold;
        var button = new Button
        {
            Name = name, Text = text, ClipText = true, MouseDefaultCursorShape = Control.CursorShape.PointingHand
        };
        button.AddThemeFontSizeOverride("font_size", size);
        button.AddThemeColorOverride("font_color", selected ? Ink : Paper);
        button.AddThemeColorOverride("font_hover_color", selected ? Ink : tint);
        button.AddThemeColorOverride("font_pressed_color", Ink);
        button.AddThemeColorOverride("font_focus_color", selected ? Ink : tint);
        button.AddThemeColorOverride("font_disabled_color", Muted);
        button.AddThemeStyleboxOverride("normal", Frame(selected ? tint : Stock, selected ? tint : Rim));
        button.AddThemeStyleboxOverride("pressed", Frame(tint.Darkened(.08f), tint));
        button.AddThemeStyleboxOverride("hover", Frame(selected ? tint.Lightened(.12f) : Panel.Lightened(.06f), tint));
        button.AddThemeStyleboxOverride("disabled", Frame(Stock, new("3c3940")));
        var focus = Frame(Colors.Transparent, Paper, 2);
        focus.DrawCenter = false;
        button.AddThemeStyleboxOverride("focus", focus);
        button.Pressed += click;
        return Place(parent, button, x, y, w, h);
    }

    internal static void Art(Control parent, ShelfPage page, float x, float y, float w, float h)
    {
        var image = new TextureRect
        {
            Texture = page.Card.Portrait,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        Place(parent, image, x, y, w, h);
    }

    internal static ScrollContainer Scroll(Control parent, float x, float y, float w, float h) =>
        Place(parent, new ScrollContainer
        {
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true
        }, x, y, w, h);

    internal static void Description(Control parent, string content, float x, float y, float w, float h)
    {
        var scroll = Scroll(parent, x, y, w, h);
        var label = new Label
        {
            Text = content, AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore
        };
        label.AddThemeFontSizeOverride("font_size", w > 600 ? 22 : content.Length > 58 ? 18 : 20);
        label.AddThemeConstantOverride("line_spacing", w > 600 ? 6 : 3);
        label.AddThemeColorOverride("font_color", Paper);
        scroll.AddChild(label);
    }

    internal static void Clear(Control parent)
    {
        foreach (var child in parent.GetChildren())
        {
            parent.RemoveChild(child);
            child.QueueFree();
        }
    }
}
