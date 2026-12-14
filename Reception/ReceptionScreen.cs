using System.Runtime.CompilerServices;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using T2Mod.Characters.Factions;
using T2Mod.Powers;
using static T2Mod.Reception.ReceptionStyle;

namespace T2Mod.Reception;

/// <summary>非阻塞接待界面。查看和搜索仅在本地进行，确认借阅才提交战斗行动。</summary>
internal sealed partial class ReceptionScreen : Control, IOverlayScreen
{
    private enum Section { Offers, Ego, Library }
    private sealed class Preference { internal LibraryFloor? Floor; }

    private static readonly ConditionalWeakTable<Player, Preference> LastView = new();
    private readonly ReceptionState _state;
    private readonly Preference _preference;
    private readonly Control _board;
    private readonly Control _body;
    private readonly Button _close;
    private LibraryFloor _floor;
    private Section _section;
    private int _egoPage;
    private bool _closed;
    private bool Locked => _state.Floor != null && _state.Floor != _floor;
    private Color Accent => new(_floor.Theme.Hue);
    private const int Wide = 1560, Tall = 840;

    public bool UseSharedBackstop => true;
    public NetScreenType ScreenType => NetScreenType.SimpleCardsView;
    public Control? DefaultFocusedControl => _close;

    internal ReceptionScreen(ReceptionState state)
    {
        _state = state;
        _preference = LastView.GetOrCreateValue(state.Player);
        _floor = state.Floor ?? _preference.Floor ?? ReceptionCatalog.Floors[state.Player.Character is BleedFaction ? 3 : 0];
        _section = state.CanUseEgo && state.Unclaimed == 0 ? Section.Ego :
            state.Next > 5 ? Section.Library : Section.Offers;
        Name = "T2ReceptionScreen";
        _board = Box(this, 0, 0, Wide, Tall, Ink, Rim);
        Band(_board, 0, 0, Wide, 3, Gold);
        _body = Place(_board, new Control(), 0, 0, Wide, Tall);
        _close = ActionButton(_board, "ReceptionClose", "返回战斗   ×", 1366, 24, 164, 52, Back);
        _close.Shortcut = new Shortcut { Events = [new InputEventKey { Keycode = Key.Escape }] };
        Resized += Arrange;
        GuiInput += ev =>
        {
            if (ev is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true }) Back();
        };
        Redraw();
    }

    public void AfterOverlayOpened()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Arrange();
        CombatManager.Instance.CombatEnded += End;
        _state.Changed += Redraw;
        TreeExiting += Detach;
        Modulate = new Color(1, 1, 1, 0);
        CreateTween().TweenProperty(this, "modulate:a", 1f, .14);
    }

    public void AfterOverlayClosed()
    {
        _closed = true;
        Detach();
        QueueFree();
    }

    public void AfterOverlayShown() => Visible = true;
    public void AfterOverlayHidden() => Visible = false;
    private void Detach()
    {
        _state.Changed -= Redraw;
        CombatManager.Instance.CombatEnded -= End;
    }
    private void End(CombatRoom _) => Close();
    private void Close()
    {
        if (!_closed) NOverlayStack.Instance?.Remove(this);
    }

    private void Arrange()
    {
        float scale = Math.Min(Size.X / (Wide + 56), Size.Y / (Tall + 130));
        if (scale <= 0) return;
        _board.Scale = Vector2.One * scale;
        _board.Position = (Size - new Vector2(Wide, Tall - 38) * scale) / 2;
    }

    private void SelectFloor(LibraryFloor floor, bool fromSearch = false)
    {
        if (!fromSearch)
        {
            _filter = "";
            _preview = null;
            _offset = 0;
        }
        _floor = floor;
        _preference.Floor = floor;
        _egoPage = 0;
        if (Locked) _section = Section.Library;
        Redraw();
    }

    private void Tab(Section section)
    {
        _section = section;
        _egoPage = 0;
        Redraw();
    }

    private void Redraw()
    {
        if (_closed) return;
        Clear(_body);
        Header();
        for (int i = 0; i < ReceptionCatalog.Floors.Length; i++)
        {
            var floor = ReceptionCatalog.Floors[i];
            bool active = _floor == floor;
            var hue = new Color(floor.Theme.Hue);
            var button = ActionButton(_body, $"ReceptionFloor{i}", "", 28, 113 + i * 71, 247, 65, () => SelectFloor(floor));
            button.AddThemeStyleboxOverride("normal", Frame(active ? Ink.Lerp(hue, .16f) : Stock, active ? hue : Stock));
            Band(button, 0, 0, active ? 6 : 3, 65, hue);
            Caption(button, $"{i + 1:00}", 16, 4, 33, 31, 17, hue);
            Caption(button, floor.Name, 55, 3, 134, 32, 22, active ? hue : Paper);
            Caption(button, floor.Theme.Focus, 55, 34, 186, 24, 16, Muted);
            if (_state.Floor == floor) Caption(button, "本场", 191, 6, 46, 26, 16, Gold);
        }

        ActionButton(_body, "ReceptionAbnoTab", "异想体书页", 301, 113, 169, 49,
            () => Tab(Section.Offers), _section == Section.Offers, accent: Accent);
        ActionButton(_body, "ReceptionEgoTab", _state.CanUseEgo && !Locked ? "E.G.O   可借" : "E.G.O", 480, 113, 156, 49,
            () => Tab(Section.Ego), _section == Section.Ego, accent: Accent);
        ActionButton(_body, "ReceptionLibraryTab", "藏书检索", 646, 113, 156, 49,
            () => Tab(Section.Library), _section == Section.Library, accent: Accent);
        var trial = _state.Trials.For(_floor);
        Caption(_body, (trial.Complete ? "课题完成   /   " : "楼层课题   /   ") + trial.Label,
            961, 104, 564, 33, 19, trial.Complete ? Jade : Accent, HorizontalAlignment.Right).Name = "ReceptionTrial";
        Caption(_body, Locked ? $"本场已定为{_state.Floor!.Name}，此处仅供查阅" :
            trial.Complete ? "情感 3 级起开放全部五张 E.G.O" : "完成后，情感 3 级起开放全部五张 E.G.O",
            961, 136, 564, 29, 16, Muted, HorizontalAlignment.Right);

        if (_section == Section.Library) Library();
        else Offers();

        Band(_body, 302, 730, 1227, 1, Rim);
        var route = _floor.Route;
        if (route.Length > 0)
        {
            Caption(_body, "共鸣", 303, 740, 70, 33, 19, Accent);
            float x = 377;
            foreach (var page in route)
            {
                bool active = _state.Active(page);
                string text = page.Card.Title + (active ? " · 生效" : _state.Has(page) ? " · 已借" : " · 未展开");
                Caption(_body, text, x, 740, 170, 33, 18, active ? Jade : _state.Has(page) ? Gold : Muted);
                x += 174;
            }
        }
        else
            Caption(_body, _floor.Theme.Motto, 303, 739, 1000, 36, 19, Accent);
        Caption(_body, _state.BookmarkUsed ? "指定书签已使用" : _state.Next > 5 ? "异想体书页已借满" : "指定书签   1 / 1",
            1320, 739, 205, 36, 18, _state.BookmarkUsed ? Muted : Gold, HorizontalAlignment.Right);
        Caption(_body, _state.Floor == null ? "首次借阅锁定本场楼层。每级借一张异想体书页，3 级另可借一张 E.G.O。可用书签从目录指定一张同阶异想体书页。" :
            _state.History + "。   " + (_state.BookmarkUsed || _state.Next > 5 ? "" : "可在藏书检索中指定一张同阶异想体书页。"),
            302, 777, 1224, 36, 18, Muted);
    }

    private void Header()
    {
        Caption(_body, "楼层接待", 28, 13, 186, 51, 37, Gold);
        Caption(_body, "L I B R A R Y    /    接  待  记  录", 31, 60, 269, 29, 15, Muted);
        Band(_body, 278, 20, 1, 60, Rim);
        Caption(_body, $"情感   {_state.Level} 级", 310, 19, 158, 42, 28, Paper);
        Caption(_body, $"硬币   {_state.Coins} / 20", 311, 60, 165, 23, 17, Muted);
        for (int n = 1; n <= 5; n++)
        {
            int x = 483 + 101 * (n - 1);
            for (int j = 0; j < 4; j++)
            {
                var color = j >= _state.Earned(n) ? new Color("49454a") :
                    j < _state.Earned(n) - _state.Reds(n) ? Jade : Rose;
                Band(_body, x + 22 * j, 31, 18, 13, color);
            }
            string label = n <= _state.Borrowed.Count ? $"{n} 级已借" : n <= _state.Level ? $"{n} 级可借" : $"等级 {n}";
            Caption(_body, label, x - 2, 51, 87, 31, 16, n == _state.Next ? Gold : Muted, HorizontalAlignment.Center);
        }
        Caption(_body, "正面 · 觉醒", 1012, 20, 150, 33, 19, Jade);
        Caption(_body, "负面 · 崩坏", 1165, 20, 151, 33, 19, Rose);
        Caption(_body, _state.PendingRed > 0 ? $"接下来 {_state.PendingRed} 枚转为负面" : "每段受创使下 2 枚转为负面",
            1012, 53, 344, 30, 17, Muted);
        Band(_body, 30, 96, 1500, 1, Rim);
    }

    private void Offers()
    {
        bool ego = _section == Section.Ego;
        int level = ego ? 0 : Math.Min(5, _state.Next);
        var pages = _state.Offer(_floor, level);
        string title = ego ? "楼层 E.G.O" : _state.Next > 5 ? "已借满" :
            $"第 {level} 级   /   负面 {_state.Reds(level)} 枚 · 正面 {_state.Earned(level) - _state.Reds(level)} 枚";
        Caption(_body, $"{_floor.Name}   ·   {title}", 302, 175, 628, 48, 26, Accent);
        string hint = ego ? (_state.Ego is { } loan ? $"本场已借「{loan.Card.Title}」。消耗后收集 {LibraryEgoRechargePower.NeededCoins} 枚新硬币回充。" :
            _state.Trials.For(_floor).Complete ? "情感 3 级起，五张任选一张。" : "3 级起每场借一张，4、5 级各多展示一张。") :
            _state.Next > 5 ? "本场已借满 5 张。可在藏书检索中查看已借书页。" :
            level == 5 ? "最终阶位。全部Ⅲ阶书页均可选。" :
            "每 4 枚按等级依次借一张。负面达 2 枚时优先出现崩坏。";
        Caption(_body, hint, 859, 177, 668, 46, 19, Muted, HorizontalAlignment.Right);
        var visible = pages.Skip(_egoPage * 3).Take(3).ToArray();
        for (int i = 0; i < visible.Length; i++)
            PageCard(visible[i], 301 + (3 - visible.Length) * 208 + i * 416, 235, false);

        if (pages.Length > 3)
        {
            var buttonText = _egoPage == 0 ? $"后 {pages.Length - 3} 张   ›" : "‹   前 3 张";
            ActionButton(_body, "ReceptionMore", buttonText, 818, 114, 126, 47,
                () => { _egoPage = 1 - _egoPage; Redraw(); }, size: 18);
        }
    }

    private void PageCard(ShelfPage page, int x, int y, bool catalog, Control? parent = null)
    {
        int index = Array.IndexOf(_floor.Pages, page);
        Color color = page.Ego ? Gold : page.Breakdown ? Rose : Jade;
        var card = Box(parent ?? _body, x, y, 395, 476, Stock, Rim);
        card.Name = $"ShelfCard{index}";
        Band(card, 0, 0, 395, 4, color);
        Art(card, page, 2, 5, 391, 179);
        Box(card, 14, 17, 99, 35, new("131318ed"), color);
        Caption(card, page.Kind, 15, 18, 97, 33, 18, color, HorizontalAlignment.Center);
        string cost = page.Cost == page.FirstCost ? $"{page.Cost} 费" : $"{page.Cost} 费 · 首次 3";
        int costWidth = page.Cost == page.FirstCost ? 70 : 128;
        Box(card, 381 - costWidth, 17, costWidth, 35, new("131318ed"), Rim);
        Caption(card, cost, 382 - costWidth, 18, costWidth - 2, 33, 18, Gold, HorizontalAlignment.Center);
        Caption(card, page.Card.Title, 17, 188, 271, 44, page.Card.Title.Length > 9 ? 23 : 27, Paper);
        ActionButton(card, $"Read{index}", "详阅  ›", 294, 194, 83, 35, () => ReadPage(page), size: 17);
        Band(card, 18, 238, 359, 1, Rim);
        Description(card, page.Summary, 18, 247, 361, 129);
        int level = page.Ego ? 0 : _state.Next;
        bool bookmark = catalog && !page.Ego && !_state.Offer(_floor, level).Contains(page);
        bool allowed = _state.CanBorrow(_floor, page, level, bookmark);
        bool full = _state.Player.PlayerCombatState?.Hand.Cards.Count >= CardPile.MaxCardsInHand;
        string destination = full ? "手牌满，放抽牌堆顶" : "加入手牌";
        string note = page.Ego
            ? (allowed ? destination : "仅本场") +
                $"  ·  消耗后集 {LibraryEgoRechargePower.NeededCoins} 枚硬币回充"
            : (allowed ? destination : "借阅后须打出才生效") + "   ·   仅本场";
        Caption(card, note, 15, 377, 365, 33, 16, Muted, HorizontalAlignment.Center);
        string label = allowed ? bookmark ? "使用书签指定借阅" : "借阅这张书页" :
            Locked ? "本场已选其他楼层" : _state.Has(page) ? "本场已借" :
            page.Ego ? _state.Ego != null ? "本场已借 E.G.O" : _state.Level < 3 ? "情感 3 级解锁" : "尚未展示" :
            _state.Next > 5 ? "已全部借阅" : page.Tier != ReceptionState.Tier(level) ? "非当前阶位" :
            _state.Level < level ? $"情感 {level} 级解锁" : "书签已使用";
        var button = ActionButton(card, $"Borrow{index}", label, 15, 413, 365, 48,
            () => Submit(page, level, bookmark), allowed, 21, color);
        button.Disabled = !allowed;
    }

    private void Submit(ShelfPage page, int level, bool bookmark)
    {
        if (_closed || !_state.CanAct || !ActiveScreenContext.Instance.IsCurrent(this) ||
            !_state.CanBorrow(_floor, page, level, bookmark)) return;
        var request = new NetBorrowPageAction
        {
            Floor = _floor.Index, Page = Array.IndexOf(_floor.Pages, page), Level = level, Bookmark = bookmark
        };
        Close();
        RunManager.Instance.ActionQueueSynchronizer.RequestEnqueue(request.ToGameAction(_state.Player));
    }
}
