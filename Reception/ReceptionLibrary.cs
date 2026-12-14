using Godot;
using static T2Mod.Reception.ReceptionStyle;

namespace T2Mod.Reception;

internal sealed partial class ReceptionScreen
{
    private string _filter = "";
    private ShelfPage? _preview;
    private int _offset;
    private readonly Dictionary<ShelfPage, string> _names = [];

    private void Library()
    {
        var query = new LineEdit
        {
            Name = "ReceptionSearch", PlaceholderText = "跨层搜索书页名、楼层或效果", ClearButtonEnabled = true,
            Text = _filter, CaretBlink = true
        };
        query.AddThemeFontSizeOverride("font_size", 19);
        query.AddThemeColorOverride("font_color", Paper);
        query.AddThemeColorOverride("font_placeholder_color", Muted);
        query.AddThemeColorOverride("caret_color", Gold);
        var style = Frame(Stock, Rim);
        style.ContentMarginLeft = 12;
        query.AddThemeStyleboxOverride("normal", style);
        Place(_body, query, 302, 179, 543, 44);
        var count = Caption(_body, "", 851, 181, 251, 40, 18, Muted, HorizontalAlignment.Right);
        count.Name = "ReceptionCount";
        Caption(_body, "选中查看完整效果", 1133, 179, 395, 44, 19, Muted, HorizontalAlignment.Center);
        var scroll = Scroll(_body, 302, 235, 808, 476);
        scroll.Name = "ReceptionShelf";
        var grid = new GridContainer { Columns = 2, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        grid.AddThemeConstantOverride("h_separation", 9);
        grid.AddThemeConstantOverride("v_separation", 9);
        scroll.AddChild(grid);
        var host = Place(_body, new Control(), 1133, 235, 395, 476);
        var entries = new Dictionary<ShelfPage, Button>();

        void Preview(LibraryFloor floor, ShelfPage page)
        {
            _preview = page;
            if (floor != _floor)
            {
                _offset = scroll.ScrollVertical;
                SelectFloor(floor, true);
                return;
            }
            Clear(host);
            foreach (var (item, button) in entries)
            {
                bool active = item == page;
                button.AddThemeStyleboxOverride("normal",
                    Frame(active ? Ink.Lerp(Accent, .12f) : Stock, active ? Accent : Stock));
            }
            PageCard(page, 0, 0, true, host);
        }

        void Results()
        {
            Clear(grid);
            Clear(host);
            entries.Clear();
            string term = _filter.Trim();
            bool egoOnly = term.Replace(".", "").Replace(" ", "").Equals("EGO", StringComparison.OrdinalIgnoreCase);
            LibraryFloor[] scope = term.Length == 0 ? [_floor] : ReceptionCatalog.Floors;
            foreach (var floor in scope)
            foreach (var page in floor.Pages)
            {
                if (egoOnly)
                {
                    if (!page.Ego) continue;
                }
                else if (term.Length != 0)
                {
                    if (!_names.TryGetValue(page, out string? name))
                        _names[page] = name = $"{floor.Name} {page.Card.Title} {page.Kind} {page.Description}";
                    if (!name.Contains(term, StringComparison.OrdinalIgnoreCase)) continue;
                }
                int index = Array.IndexOf(floor.Pages, page);
                var button = ActionButton(grid, $"Library{floor.Index}_{index}", "", 0, 0, 0, 0, () => Preview(floor, page));
                button.CustomMinimumSize = new Vector2(370, 86);
                button.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                var color = page.Ego ? Gold : page.Breakdown ? Rose : Jade;
                Art(button, page, 7, 7, 91, 72);
                Band(button, 7, 77, 91, 2, color);
                Caption(button, page.Card.Title, 111, 9, 216, 35, 21, Paper);
                Caption(button, $"{page.Cost} 费", 324, 11, 53, 31, 17, Gold, HorizontalAlignment.Right);
                Caption(button, floor.Name + "   /   " + page.Kind, 112, 47, 193, 30, 17, color);
                string mark = _state.Active(page) ? "生效中" : _state.Has(page) ? "已借" :
                    floor.Theme.Route.Contains(page.Key) ? "共鸣" : "";
                Caption(button, mark, 307, 47, 69, 30, 16, Gold, HorizontalAlignment.Right);
                entries[page] = button;
            }
            count.Text = $"{(term.Length == 0 ? _floor.Name : "全部楼层")}   /   {entries.Count} 张";
            if (entries.Count == 0)
            {
                Caption(host, "没有找到符合条件的书页", 0, 161, 395, 52, 21, Paper, HorizontalAlignment.Center);
                ActionButton(host, "ClearSearch", "清空搜索", 98, 232, 199, 51, () =>
                {
                    query.Text = _filter = "";
                    Results();
                });
                return;
            }
            var choice = _preview != null && entries.ContainsKey(_preview) ? _preview :
                entries.Keys.FirstOrDefault(_floor.Pages.Contains);
            if (choice != null) Preview(_floor, choice);
            else Caption(host, "点选左侧结果，切换到对应楼层。", 0, 186, 395, 50, 20, Muted, HorizontalAlignment.Center);
            scroll.SetDeferred("scroll_vertical", _offset);
        }

        query.TextChanged += text =>
        {
            _filter = text;
            _preview = null;
            _offset = 0;
            Results();
        };
        Results();
    }
}
