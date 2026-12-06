using Godot;

namespace T2Mod.Characters.KeyPages;

internal static class KeyPagePickerStyle
{
    internal static readonly Color Shell = new("182330");
    internal static readonly Color Rail = new("111c28");
    internal static readonly Color Well = new("101a25");
    internal static readonly Color Raised = new("1b2a39");
    internal static readonly Color Border = new("34485a");
    internal static readonly Color Paper = new("edf1f0");
    internal static readonly Color Muted = new("acbecc");
    internal static readonly Color Gold = new("edc483");
    private static readonly Color DarkInk = new("151a20");

    internal static PanelContainer Panel(Color background, Color border, int padding)
    {
        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", Box(background, border, 8, padding, padding));
        return panel;
    }

    internal static VBoxContainer Stack(int gap)
    {
        var stack = new VBoxContainer();
        stack.AddThemeConstantOverride("separation", gap);
        return stack;
    }

    internal static HBoxContainer Row(int gap)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", gap);
        row.Alignment = BoxContainer.AlignmentMode.Begin;
        return row;
    }

    internal static ScrollContainer Scroll(string name)
    {
        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            FollowFocus = true,
        };
        if (name.Length > 0) scroll.Name = name;
        return scroll;
    }

    internal static void Fill(ScrollContainer scroll, Control content)
    {
        content.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        scroll.AddChild(content);
    }

    internal static Label Text(string content, int size, Color color, bool wrap = false)
    {
        var label = new Label { Text = content, MouseFilter = Control.MouseFilterEnum.Ignore };
        if (wrap) label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color);
        return label;
    }

    internal static Button AddButton(Container parent, string name, string label, Action onPress, bool small = false, bool primary = false)
    {
        var button = ButtonControl(name, label, small, primary);
        parent.AddChild(button);
        button.Pressed += onPress;
        return button;
    }

    internal static Button ButtonControl(string name, string label, bool small, bool primary = false)
    {
        var button = new Button { Name = name, Text = label, CustomMinimumSize = new Vector2(0, small ? 28 : 33) };
        button.AddThemeFontSizeOverride("font_size", small ? 14 : 17);
        button.AddThemeColorOverride("font_color", primary ? DarkInk : Paper);
        button.AddThemeColorOverride("font_hover_color", primary ? DarkInk : Paper);
        button.AddThemeColorOverride("font_pressed_color", primary ? DarkInk : Gold);
        button.AddThemeColorOverride("font_hover_pressed_color", primary ? DarkInk : Gold);
        button.AddThemeColorOverride("font_focus_color", primary ? DarkInk : Paper);
        button.AddThemeColorOverride("font_disabled_color", Muted);
        ConfigureButton(button, primary ? Gold : Raised, primary ? Gold : Border,
            primary ? new Color("f5d59f") : new Color("284051"), primary ? Gold : new Color("303c43"), Gold);
        return button;
    }

    internal static void StyleSearch(LineEdit search)
    {
        search.AddThemeFontSizeOverride("font_size", 16);
        search.AddThemeColorOverride("font_color", Paper);
        search.AddThemeColorOverride("font_placeholder_color", Muted);
        search.AddThemeColorOverride("caret_color", Gold);
        search.AddThemeColorOverride("selection_color", new Color("3d6077"));
        search.AddThemeStyleboxOverride("normal", Box(Raised, Border, 6, 10, 5));
        search.AddThemeStyleboxOverride("focus", FocusBox(Gold));
    }

    internal static void StyleTile(Button button, Color grade)
    {
        ConfigureButton(button, Raised, Border, new Color("263b4c"), new Color("323e43"), grade);
    }

    private static void ConfigureButton(Button button, Color normal, Color rim, Color hover, Color pressed, Color accent)
    {
        StyleBoxFlat State(Color background, Color border) => Box(background, border, 6, 9, 4);

        button.AddThemeStyleboxOverride("normal", State(normal, rim));
        button.AddThemeStyleboxOverride("hover", State(hover, accent));
        button.AddThemeStyleboxOverride("pressed", State(pressed, Gold));
        button.AddThemeStyleboxOverride("hover_pressed", State(pressed.Lightened(.07f), Gold));
        button.AddThemeStyleboxOverride("disabled", State(new Color("24313e"), Border));
        button.AddThemeStyleboxOverride("focus", FocusBox(Gold));
    }

    private static StyleBoxFlat FocusBox(Color color)
    {
        var style = Box(Colors.Transparent, color, 6, 0, 0);
        style.SetBorderWidthAll(2);
        style.DrawCenter = false;
        return style;
    }

    private static StyleBoxFlat Box(Color background, Color border, int radius, int horizontal, int vertical)
    {
        var style = new StyleBoxFlat
        {
            BgColor = background, BorderColor = border,
            ContentMarginLeft = horizontal, ContentMarginRight = horizontal,
            ContentMarginTop = vertical, ContentMarginBottom = vertical,
        };
        style.SetCornerRadiusAll(radius);
        style.SetBorderWidthAll(1);
        return style;
    }

    internal static void Mark(Button button, bool selected)
    {
        button.ToggleMode = true;
        button.SetPressedNoSignal(selected);
    }

    internal static void Clear(Control container)
    {
        foreach (var child in container.GetChildren())
        {
            container.RemoveChild(child);
            child.QueueFree();
        }
    }

    internal static int GradeRank(string grade) => grade switch
    {
        "Unique" => 3, "Rare" => 2, "Uncommon" => 1, _ => 0,
    };

    internal static Color GradeColor(string grade) => grade switch
    {
        "Unique" => Gold, "Rare" => new Color("c9afe7"), "Uncommon" => new Color("9bc5ee"), _ => new Color("a2c3b7"),
    };
}
