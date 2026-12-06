using Godot;
using MegaCrit.Sts2.Core.Nodes;
using System.Text;
using T2Mod.Powers;
using static T2Mod.Characters.KeyPages.KeyPagePickerStyle;

namespace T2Mod.Characters.KeyPages;

internal sealed class KeyPagePicker : IDisposable
{
    private enum View { Core, Sources, Passives }

    private const int ResultsPerPage = 24;
    private static KeyPagePicker? _active;
    private static readonly KeyPassive[] Transfers = KeyPageCatalog.Passives.Where(passive => passive.Transferable).ToArray();

    private readonly CanvasLayer _layer;
    private readonly Control _surface;
    private readonly VBoxContainer _layout;
    private readonly TaskCompletionSource<int[]?>? _choice;
    private readonly HashSet<int> _selected;
    private readonly Dictionary<int, Button> _chapterButtons = [];
    private readonly Dictionary<int, (Button Button, Label Equipped)> _bookButtons = [];
    private readonly bool _readOnly;
    private readonly KeyPageStatusPower? _combat;
    private readonly int[] _chapters = [-1, -1];
    private readonly int[] _pages = [0, 0, 0];
    private readonly string[] _searchTerms = ["", "", ""];
    private readonly HashSet<int> _expandedPassives = [];

    private KeyPage? _page;
    private KeyPage? _source;
    private KeyPassive? _sourceFilter;
    private View _view;
    private View _lastTransferView = View.Sources;
    private bool _onlySelected;

    private Button _coreTab = null!;
    private Button _transferTab = null!;
    private Button _sourcesTab = null!;
    private Button _passivesTab = null!;
    private Button _selectedFilter = null!;
    private Button _back = null!;
    private Button _confirm = null!;
    private Button _previous = null!;
    private Button _next = null!;
    private LineEdit _search = null!;
    private Label _context = null!;
    private Label _resultCount = null!;
    private Label _pageNumber = null!;
    private Label _selectedCount = null!;
    private ScrollContainer _catalogScroll = null!;
    private ScrollContainer _configurationScroll = null!;
    private VBoxContainer _catalog = null!;
    private VBoxContainer _configuration = null!;
    private PanelContainer? _chapterRail;
    private PanelContainer _configurationPanel = null!;
    private OptionButton? _chapterSelect;
    private GridContainer? _shelf;

    private int Chapter => _chapters[_view == View.Core ? 0 : 1];
    private int PageNumber => _pages[(int)_view];
    private bool InSource => _view == View.Sources && _source != null;
    private bool HasPinnedSource => _view == View.Sources && _sourceFilter != null;

    private KeyPagePicker(string title, KeyPage? page = null, int[]? selected = null, KeyPageStatusPower? combat = null,
        TaskCompletionSource<int[]?>? choice = null)
    {
        _choice = choice;
        _readOnly = page != null;
        _combat = combat;
        _page = page;
        _selected = new HashSet<int>(selected ?? []);
        _view = _readOnly ? View.Passives : View.Core;
        _layer = new CanvasLayer { Name = "T2KeyPagePicker", Layer = 120 };
        _layer.TreeExiting += () =>
        {
            if (_active == this) _active = null;
            _choice?.TrySetResult(null);
        };

        _surface = new Control { Name = "KeyPagePickerSurface" };
        _layer.AddChild(_surface);
        _surface.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var dim = new ColorRect { Color = new Color("080d15e9") };
        _surface.AddChild(dim);
        dim.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var margin = new MarginContainer();
        _surface.AddChild(margin);
        margin.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        foreach (string side in new[] { "left", "right", "top", "bottom" })
            margin.AddThemeConstantOverride($"margin_{side}", 22);

        bool waiting = choice == null && page == null;
        Control parent = margin;
        if (waiting)
        {
            var center = new CenterContainer();
            margin.AddChild(center);
            parent = center;
        }
        var panel = Panel(Shell, Border, waiting ? 26 : 18);
        parent.AddChild(panel);
        _layout = Stack(13);
        panel.AddChild(_layout);
        _layout.AddChild(Text(title, 29, Paper));
        NGame.Instance!.AddChild(_layer);
    }

    internal static async Task<int[]?> Choose()
    {
        var choice = new TaskCompletionSource<int[]?>();
        using var picker = new KeyPagePicker("配置核心书页", choice: choice);
        _active = picker;
        picker.Build();
        return await choice.Task;
    }

    internal static void Inspect(KeyPage page, int[] transfers, KeyPageStatusPower? combat = null)
    {
        if (_active != null || NGame.Instance == null) return;
        _active = new KeyPagePicker("本局核心书页", page, transfers, combat);
        _active.Build();
    }

    internal static IDisposable WaitForPlayer() => new KeyPagePicker("等待队友选定核心书页");

    private void Build()
    {
        if (!_readOnly)
        {
            var tabs = Row(8);
            _layout.AddChild(tabs);
            _coreTab = AddButton(tabs, "KeyCoreTab", "核心书页", () => ChangeView(View.Core));
            _transferTab = AddButton(tabs, "KeyTransferTab", "被动转移", () => ChangeView(_lastTransferView));
        }

        var columns = Row(11);
        columns.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        _layout.AddChild(columns);
        if (!_readOnly) BuildChapters(columns);
        BuildCatalog(columns);
        BuildConfiguration(columns);

        var footer = Row(9);
        _layout.AddChild(footer);
        _selectedCount = Text("", 16, Muted);
        _selectedCount.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        footer.AddChild(_selectedCount);
        _confirm = AddButton(footer, "KeyPageConfirm", _readOnly ? "关闭" : "确认开局", Confirm, primary: true);
        _confirm.CustomMinimumSize = new Vector2(124, 37);

        UpdateToolbar();
        RenderCatalog();
        RenderConfiguration();
        _surface.Resized += FitLayout;
        FitLayout();
        (_readOnly ? (Control)_confirm : _search).CallDeferred(Control.MethodName.GrabFocus);
    }

    private void BuildChapters(HBoxContainer columns)
    {
        var rail = Panel(Rail, Border, 8);
        _chapterRail = rail;
        rail.CustomMinimumSize = new Vector2(134, 0);
        columns.AddChild(rail);
        var column = Stack(8);
        rail.AddChild(column);
        column.AddChild(Text("章节索引", 16, Muted));
        var scroll = Scroll("");
        column.AddChild(scroll);
        var buttons = Stack(3);
        Fill(scroll, buttons);

        void AddChapter(int id, string title)
        {
            var button = AddButton(buttons, $"KeyChapter{id}", title, () => ChangeChapter(id), small: true);
            button.Alignment = HorizontalAlignment.Left;
            _chapterButtons[id] = button;
        }

        AddChapter(-1, "全部章节");
        for (int id = 0; id < KeyPageCatalog.Chapters.Length; id++) AddChapter(id, KeyPageCatalog.Chapters[id]);
    }

    private void BuildCatalog(HBoxContainer columns)
    {
        var panel = Panel(Well, Border, 12);
        panel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        columns.AddChild(panel);
        var body = Stack(9);
        panel.AddChild(body);

        if (!_readOnly)
        {
            var options = Row(6);
            body.AddChild(options);
            _sourcesTab = AddButton(options, "KeySourcesTab", "按来源书页", () => ChangeView(View.Sources), small: true);
            _passivesTab = AddButton(options, "KeyPassivesTab", "按被动名称", () => ChangeView(View.Passives), small: true);
            _selectedFilter = AddButton(options, "KeyOnlySelected", "只看已转移", FilterSelected, small: true);

            _chapterSelect = new OptionButton { Name = "KeyCompactChapters", Visible = false };
            _chapterSelect.AddItem("全部章节");
            foreach (string chapter in KeyPageCatalog.Chapters) _chapterSelect.AddItem(chapter);
            _chapterSelect.ItemSelected += index => ChangeChapter((int)index - 1);
            body.AddChild(_chapterSelect);
        }

        var searchRow = Row(6);
        body.AddChild(searchRow);
        _back = AddButton(searchRow, "KeySourceBack", "‹ 返回", Back, small: true);
        _search = new LineEdit
        {
            Name = "KeyCatalogSearch", ClearButtonEnabled = true, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 36), MaxLength = 80,
        };
        StyleSearch(_search);
        _search.TextChanged += Search;
        searchRow.AddChild(_search);
        _context = Text("", 19, Paper, wrap: true);
        _context.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        searchRow.AddChild(_context);

        _catalogScroll = Scroll("KeyCatalogScroll");
        body.AddChild(_catalogScroll);
        _catalog = Stack(7);
        Fill(_catalogScroll, _catalog);
        _catalogScroll.Resized += FitShelf;

        var pager = Row(5);
        body.AddChild(pager);
        _resultCount = Text("", 14, Muted);
        _resultCount.Name = "KeyCatalogCount";
        _resultCount.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        pager.AddChild(_resultCount);
        _previous = AddButton(pager, "KeyPreviousPage", "上一页", () => MovePage(-1), small: true);
        _pageNumber = Text("", 14, Muted);
        _pageNumber.HorizontalAlignment = HorizontalAlignment.Center;
        _pageNumber.CustomMinimumSize = new Vector2(55, 0);
        pager.AddChild(_pageNumber);
        _next = AddButton(pager, "KeyNextPage", "下一页", () => MovePage(1), small: true);
    }

    private void BuildConfiguration(HBoxContainer columns)
    {
        var panel = Panel(Rail, Border, 12);
        _configurationPanel = panel;
        panel.CustomMinimumSize = new Vector2(282, 0);
        columns.AddChild(panel);
        var body = Stack(9);
        panel.AddChild(body);
        body.AddChild(Text("当前配置", 20, Paper));
        _configurationScroll = Scroll("KeyConfigurationScroll");
        body.AddChild(_configurationScroll);
        _configuration = Stack(9);
        Fill(_configurationScroll, _configuration);
    }

    private void ChangeView(View view)
    {
        if (_readOnly) return;
        _view = view;
        if (view != View.Core) _lastTransferView = view;
        if (view == View.Sources) { _source = null; _sourceFilter = null; }
        UpdateToolbar();
        RenderCatalog();
    }

    private void ChangeChapter(int id)
    {
        _chapters[_view == View.Core ? 0 : 1] = id;
        if (_view != View.Core) _pages[(int)View.Passives] = _pages[(int)View.Sources] = 0;
        else _pages[(int)View.Core] = 0;
        _source = null;
        UpdateToolbar();
        RenderCatalog();
    }

    private void Search(string query)
    {
        _searchTerms[(int)_view] = query;
        _pages[(int)_view] = 0;
        RenderCatalog();
    }

    private void FilterSelected()
    {
        _onlySelected = !_onlySelected;
        _pages[(int)View.Passives] = 0;
        UpdateToolbar();
        RenderCatalog();
    }

    private void MovePage(int direction)
    {
        _pages[(int)_view] += direction;
        RenderCatalog();
    }

    private void Back()
    {
        if (InSource) _source = null;
        else
        {
            _sourceFilter = null;
            _view = _lastTransferView = View.Passives;
        }
        UpdateToolbar();
        RenderCatalog();
    }

    private void OpenSource(KeyPage page)
    {
        _source = page;
        UpdateToolbar();
        RenderCatalog();
    }

    private void FindSources(KeyPassive passive)
    {
        _view = View.Sources;
        _chapters[1] = -1;
        _pages[(int)View.Sources] = 0;
        _source = null;
        _sourceFilter = passive;
        UpdateToolbar();
        RenderCatalog();
    }

    private void UpdateToolbar()
    {
        if (!_readOnly)
        {
            Mark(_coreTab, _view == View.Core);
            Mark(_transferTab, _view != View.Core);
            _sourcesTab.GetParent<Control>().Visible = _view != View.Core;
            Mark(_sourcesTab, _view == View.Sources);
            Mark(_passivesTab, _view == View.Passives);
            _selectedFilter.Visible = _view == View.Passives;
            Mark(_selectedFilter, _onlySelected);
            foreach (var (id, button) in _chapterButtons) Mark(button, Chapter == id);
            _chapterSelect?.Select(Chapter + 1);
        }

        _back.Visible = InSource || HasPinnedSource;
        _back.Text = InSource ? "‹ 返回来源书页" : "‹ 返回被动列表";
        _context.Visible = _back.Visible;
        _context.Text = InSource ? _source!.Title : $"{_sourceFilter?.Title}的来源";
        _search.Visible = !_back.Visible;
        _search.Text = _searchTerms[(int)_view];
        _search.PlaceholderText = _view switch
        {
            View.Core => "搜索核心书页或固有被动",
            View.Sources => "搜索来源书页、被动或效果",
            _ => "搜索被动、效果或来源书页",
        };
    }

    private void RenderCatalog(int scroll = 0)
    {
        _shelf = null;
        _bookButtons.Clear();
        Clear(_catalog);

        if (InSource)
        {
            var passives = InnateOf(_source).ToArray();
            SetResults(passives.Length, "项被动", paginated: false);
            foreach (var passive in passives) AddPassive(_catalog, passive, showSources: false);
        }
        else if (_view == View.Passives)
        {
            var passives = FilterPassives();
            SetResults(passives.Length, "项被动");
            foreach (var passive in passives.Skip(PageNumber * ResultsPerPage).Take(ResultsPerPage))
                AddPassive(_catalog, passive, showSources: true);
            if (passives.Length == 0) _catalog.AddChild(Text(_onlySelected ? "当前筛选下没有已转移的被动。" : "没有找到匹配的被动。", 17, Muted));
        }
        else
        {
            var books = FilterBooks();
            SetResults(books.Length, "张书页");
            _shelf = new GridContainer { Name = "KeyBookShelf", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            _shelf.AddThemeConstantOverride("h_separation", 7);
            _shelf.AddThemeConstantOverride("v_separation", 7);
            _catalog.AddChild(_shelf);
            FitShelf();
            foreach (var page in books.Skip(PageNumber * ResultsPerPage).Take(ResultsPerPage))
                _shelf.AddChild(BookTile(page));
            if (books.Length == 0) _catalog.AddChild(Text("没有找到匹配的书页。", 17, Muted));
        }

        _catalogScroll.SetDeferred(ScrollContainer.PropertyName.ScrollVertical, scroll);
    }

    private void FitShelf()
    {
        if (_shelf != null) _shelf.Columns = Math.Clamp((int)(_catalogScroll.Size.X / 242), 1, 5);
    }

    private void FitLayout()
    {
        bool compact = _surface.Size.X < 950;
        if (_chapterRail != null) _chapterRail.Visible = !compact;
        if (_chapterSelect != null) _chapterSelect.Visible = compact;
        float sidebarWidth = compact ? 219 : Math.Clamp(_surface.Size.X * .186f, 270, 360);
        _configurationPanel.CustomMinimumSize = new Vector2(sidebarWidth, 0);
        FitShelf();
    }

    private void SetResults(int total, string suffix, bool paginated = true)
    {
        _resultCount.Text = $"{total} {suffix}";
        int count = Math.Max(1, (total + ResultsPerPage - 1) / ResultsPerPage);
        if (paginated) _pages[(int)_view] = Math.Clamp(PageNumber, 0, count - 1);
        _previous.Visible = _next.Visible = _pageNumber.Visible = paginated && count > 1;
        _previous.Disabled = PageNumber == 0;
        _next.Disabled = PageNumber == count - 1;
        _pageNumber.Text = $"{PageNumber + 1} / {count}";
    }

    private KeyPage[] FilterBooks()
    {
        var query = _searchTerms[(int)_view];
        return KeyPageCatalog.Pages.Where(page => Chapter < 0 || page.Chapter == Chapter)
            .Where(page => _view == View.Sources
                ? _sourceFilter != null ? _sourceFilter.Sources.Contains(page.Id) :
                    InnateOf(page).Any(passive => passive.Transferable) &&
                    (Matches(query, page.Title, page.GradeName) || InnateOf(page).Any(passive => MatchesPassive(passive, query, false)))
                : Matches(query, page.Title, page.RangeName, page.GradeName) ||
                    InnateOf(page).Any(passive => Matches(query, passive.Title, passive.SearchAlias)))
            .OrderByDescending(page => page.Chapter == 8 ? -1 : page.Chapter).ThenByDescending(page => GradeRank(page.Grade))
            .ThenBy(page => page.Id).ToArray();
    }

    private KeyPassive[] FilterPassives()
    {
        var query = _searchTerms[(int)_view];
        var inventory = _readOnly && _page != null ? KeyPageCatalog.Equipped(_page, _selected) : Transfers;
        return inventory.Where(passive => !_onlySelected || IsTransferred(passive.Id))
            .Where(passive => Chapter < 0 || passive.Sources.Any(id => KeyPageCatalog.FindPage(id)?.Chapter == Chapter))
            .Where(passive => MatchesPassive(passive, query, true))
            .OrderByDescending(passive => query.Length > 0 && Matches(query, passive.Title))
            .ThenBy(passive => !IsInnate(passive.Id)).ThenBy(passive => !IsTransferred(passive.Id))
            .ThenBy(passive => passive.Id).ToArray();
    }

    private Button BookTile(KeyPage page)
    {
        bool picking = _view == View.Core;
        var button = ButtonControl(picking ? $"KeyCore{page.Id}" : $"KeySource{page.Id}", "", false);
        button.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        button.CustomMinimumSize = new Vector2(118, 94);
        var color = GradeColor(page.Grade);
        StyleTile(button, color);
        var spine = new ColorRect { Color = color, MouseFilter = Control.MouseFilterEnum.Ignore };
        button.AddChild(spine);
        spine.AnchorBottom = 1;
        spine.OffsetLeft = 1;
        spine.OffsetRight = 4;
        spine.OffsetTop = 7;
        spine.OffsetBottom = -7;
        var inset = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        button.AddChild(inset);
        inset.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        inset.AddThemeConstantOverride("margin_left", 12);
        inset.AddThemeConstantOverride("margin_right", 8);
        inset.AddThemeConstantOverride("margin_top", 6);
        inset.AddThemeConstantOverride("margin_bottom", 6);
        var cover = Stack(3);
        cover.MouseFilter = Control.MouseFilterEnum.Ignore;
        inset.AddChild(cover);
        var trim = Row(5);
        trim.MouseFilter = Control.MouseFilterEnum.Ignore;
        cover.AddChild(trim);
        var rarity = Text($"{page.GradeName}  ·  {page.ChapterName}", 13, color);
        rarity.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        trim.AddChild(rarity);
        var equipped = Text("已装备", 13, Gold);
        equipped.Visible = false;
        trim.AddChild(equipped);
        var name = Text(page.Title, 18, Paper, wrap: true);
        name.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        name.MaxLinesVisible = 2;
        cover.AddChild(name);
        int count = picking ? page.Innate.Length : InnateOf(page).Count(passive => passive.Transferable);
        cover.AddChild(Text(picking ? $"{page.RangeName} · 固有被动 {count} 项" : $"可转移 {count} 项", 13, Muted));
        button.TooltipText = page.Title;

        if (picking)
        {
            _bookButtons[page.Id] = (button, equipped);
            bool current = _page?.Id == page.Id;
            Mark(button, current);
            equipped.Visible = current;
            button.Pressed += () =>
            {
                _page = page;
                SetEquipped();
                RenderConfiguration(0);
            };
        }
        else button.Pressed += () => OpenSource(page);
        return button;
    }

    private void SetEquipped()
    {
        foreach (var (id, (button, equipped)) in _bookButtons)
        {
            bool current = _page?.Id == id;
            Mark(button, current);
            equipped.Visible = current;
        }
    }

    private void AddPassive(VBoxContainer column, KeyPassive passive, bool showSources)
    {
        var panel = Panel(Raised, Border, 9);
        column.AddChild(panel);
        var card = Stack(5);
        card.Name = $"KeyPassive{passive.Id}";
        panel.AddChild(card);
        var header = Row(7);
        card.AddChild(header);
        var name = Text(passive.Title, 18, Paper, wrap: true);
        name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        header.AddChild(name);

        if (IsInnate(passive.Id) || !passive.Transferable)
            header.AddChild(Text(IsInnate(passive.Id) ? "当前核心固有" : "书页专属", 14, Gold));
        else if (!_readOnly)
        {
            var toggle = ButtonControl($"KeyToggle{passive.Id}", "", true);
            toggle.CustomMinimumSize = new Vector2(89, 29);
            header.AddChild(toggle);
            UpdatePassiveButton(toggle, passive.Id);
            toggle.Pressed += () => TogglePassive(passive, toggle);
        }

        card.AddChild(Text(PassiveEffect(passive), 16, Paper, wrap: true));
        if (!showSources) return;
        var sources = passive.Sources.Select(KeyPageCatalog.FindPage).OfType<KeyPage>().ToArray();
        if (sources.Length == 0) return;
        var sourceRow = Row(7);
        card.AddChild(sourceRow);
        string names = string.Join("、", sources.Take(2).Select(page => page.Title));
        if (sources.Length > 2) names += $" 等 {sources.Length} 张";
        var origin = Text($"来源 · {names}", 14, Muted, wrap: true);
        origin.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        sourceRow.AddChild(origin);
        if (!_readOnly) AddButton(sourceRow, $"KeyOrigins{passive.Id}", "查看来源", () => FindSources(passive), small: true);
    }

    private void TogglePassive(KeyPassive passive, Button? button = null)
    {
        if (_readOnly || !passive.Transferable || IsInnate(passive.Id)) return;
        bool added = _selected.Add(passive.Id);
        if (!added) _selected.Remove(passive.Id);
        if (button == null || (_view == View.Passives && _onlySelected && !added))
            RenderCatalog(_catalogScroll.ScrollVertical);
        else UpdatePassiveButton(button, passive.Id);
        RenderConfiguration(_configurationScroll.ScrollVertical);
    }

    private void UpdatePassiveButton(Button button, int id)
    {
        bool selected = IsTransferred(id);
        Mark(button, selected);
        button.Text = selected ? "✓ 已转移" : "+ 转移";
        button.TooltipText = selected ? "点击移除这项被动" : "点击转移这项被动";
    }

    private void RenderConfiguration(int scroll = 0)
    {
        Clear(_configuration);
        int innateCount = _page?.Innate.Length ?? 0;
        int transferCount = _selected.Count(IsTransferred);
        _selectedCount.Text = _page == null
            ? $"已转移 {transferCount} 项  ·  请选择核心书页"
            : $"{_page.Title}    固有 {innateCount} 项  ·  已转移 {transferCount} 项";
        _confirm.Disabled = !_readOnly && _page == null;

        if (_page is { } page)
        {
            var summary = Panel(Raised, Border, 9);
            _configuration.AddChild(summary);
            var column = Stack(6);
            summary.AddChild(column);
            column.AddChild(Text(page.Title, 22, Paper, wrap: true));
            column.AddChild(Text($"{page.GradeName} · {page.ChapterName} · {page.RangeName}", 14, GradeColor(page.Grade), wrap: true));
            column.AddChild(Text(page.CombatSummary, 16, Paper, wrap: true));
            var original = Text(page.SourceSummary, 14, Muted, wrap: true);
            original.Visible = false;
            var expand = AddButton(column, "KeyOriginalStats", "查看原作数值", () => original.Visible = !original.Visible, small: true);
            expand.Alignment = HorizontalAlignment.Left;
            column.AddChild(original);
        }
        else _configuration.AddChild(Text("选定核心书页后，这里会显示它的数值和固有被动。", 16, Muted, wrap: true));

        if (!_readOnly)
        {
            AddEquippedGroup("固有被动", InnateOf(_page), canRemove: false);
            AddEquippedGroup("已转移", _selected.Where(IsTransferred).Order().Select(KeyPageCatalog.FindPassive).OfType<KeyPassive>(), canRemove: true);
        }
        _configurationScroll.SetDeferred(ScrollContainer.PropertyName.ScrollVertical, scroll);
    }

    private void AddEquippedGroup(string title, IEnumerable<KeyPassive> abilities, bool canRemove)
    {
        var entries = abilities.ToArray();
        _configuration.AddChild(Text($"{title} · {entries.Length}", 16, Gold));
        foreach (var passive in entries)
        {
            var row = Row(4);
            row.Name = $"KeyEquipped{passive.Id}";
            _configuration.AddChild(row);
            var detail = Text(PassiveEffect(passive), 14, Muted, wrap: true);
            detail.Visible = _expandedPassives.Contains(passive.Id);
            var name = AddButton(row, $"KeyEquippedName{passive.Id}", passive.Title, () =>
            {
                bool show = _expandedPassives.Add(passive.Id);
                if (!show) _expandedPassives.Remove(passive.Id);
                detail.Visible = show;
            }, small: true);
            name.Alignment = HorizontalAlignment.Left;
            name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            name.ClipText = true;
            name.TooltipText = passive.Title;
            if (canRemove) AddButton(row, $"KeyRemove{passive.Id}", "移除", () => TogglePassive(passive), small: true);
            _configuration.AddChild(detail);
        }
    }

    private void Confirm()
    {
        if (_readOnly) Dispose();
        else if (_page is { } page) _choice?.TrySetResult([page.Id, .. KeyPageCatalog.FilterTransfers(page, _selected)]);
    }

    private bool IsInnate(int id) => _page?.Innate.Contains(id) == true;
    private bool IsTransferred(int id) => _selected.Contains(id) && !IsInnate(id);
    private string PassiveEffect(KeyPassive passive) => passive.Effect + _combat?.Progress(passive);

    private static IEnumerable<KeyPassive> InnateOf(KeyPage? page) =>
        (page?.Innate ?? []).Select(KeyPageCatalog.FindPassive).OfType<KeyPassive>();

    private static bool MatchesPassive(KeyPassive passive, string query, bool includeSources) =>
        Matches(query, passive.Title, passive.SearchAlias, passive.Effect) || includeSources &&
            passive.Sources.Any(id => Matches(query, KeyPageCatalog.FindPage(id)?.Title ?? ""));

    private static bool Matches(string query, params string[] fields)
    {
        query = Normalize(query);
        if (query.Length == 0) return true;
        var words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string text = Normalize(string.Join(' ', fields));
        return words.All(word => text.Contains(word, StringComparison.OrdinalIgnoreCase));
    }

    private static string Normalize(string text) =>
        text.Trim().Normalize(NormalizationForm.FormKC).Replace('菫', '堇').Replace('纱', '紗').Replace('頁', '页');

    public void Dispose()
    {
        if (_active == this) _active = null;
        if (GodotObject.IsInstanceValid(_layer) && !_layer.IsQueuedForDeletion()) _layer.QueueFree();
    }
}
