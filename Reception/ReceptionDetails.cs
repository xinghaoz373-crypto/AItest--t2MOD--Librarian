using Godot;
using MegaCrit.Sts2.Core.Entities.Cards;
using T2Mod.Cards;
using T2Mod.Powers;
using static T2Mod.Reception.ReceptionStyle;

namespace T2Mod.Reception;

internal sealed partial class ReceptionScreen
{
    private Control? _details;
    private void Back()
    {
        if (_details == null)
        {
            Close();
            return;
        }
        _details.QueueFree();
        _details = null;
        _body.Visible = true;
        _close.Text = "返回战斗   ×";
    }

    private void ReadPage(ShelfPage page)
    {
        if (_details != null) return;
        _body.Visible = false;
        _close.Text = "返回书架   ×";
        var sheet = _details = Place(_board, new Control { Name = "ReceptionDetails" }, 0, 0, Wide, Tall);
        sheet.MouseFilter = MouseFilterEnum.Ignore;
        Color color = page.Ego ? Gold : page.Breakdown ? Rose : Jade;
        Caption(sheet, _floor.Name + "    /    " + page.Kind, 38, 23, 870, 54, 30, Accent);
        Band(sheet, 37, 95, 1485, 1, Rim);
        var frame = Box(sheet, 38, 128, 544, 414, Stock, color);
        Art(frame, page, 4, 4, 536, 406);
        Caption(sheet, _floor.Theme.Focus, 40, 554, 545, 41, 22, Accent);
        Description(sheet, _floor.Theme.Motto, 41, 608, 537, 93);
        string type = page.Card.Type switch
        {
            CardType.Attack => "攻击", CardType.Skill => "技能", CardType.Power => "能力", _ => "书页"
        };
        Caption(sheet, page.Card.Title, 637, 112, 620, 72, 42, Paper);
        Caption(sheet, $"{type}  /  基础 {page.Cost} 费", 1226, 128, 284, 53, 23, Gold, HorizontalAlignment.Right);
        string text = page.Description;
        if (page.Ego && !text.Contains("回到弃牌堆"))
            text += $"\n消耗后收集 {LibraryEgoRechargePower.NeededCoins} 枚新情感硬币，回到弃牌堆。";
        if (page.FirstCost < page.Cost)
            text += $"\n借阅时，首次打出前基础费用降至 {page.FirstCost}。";
        var below = MassClash.Preview(page.Card, _state.Player.Creature);
        var route = _floor.Route;
        bool combo = route.Contains(page);
        Description(sheet, text, 640, 203, 869, below == null && !combo ? 456 : 257);
        if (below != null || combo)
        {
            var info = Box(sheet, 636, 481, 877, 207, Stock, Rim);
            string title = below != null ? "群攻预判   /   按当前敌方意图" : "楼层共鸣   /   同时展开以下书页";
            Caption(info, title, 20, 10, 835, 40, 21, Accent);
            string notes = below ?? string.Join("    ", route.Select(item =>
                item.Card.Title + (_state.Active(item) ? "（生效）" : _state.Has(item) ? "（已借）" : "（缺少）"))) +
                "\n" + route[^1].Description;
            Description(info, notes, 20, 54, 831, 139);
        }
        Band(sheet, 37, 714, 1485, 1, Rim);
        var trial = _state.Trials.For(_floor);
        Caption(sheet, $"楼层课题    /    {trial.Label}", 39, 733, 1035, 39, 22, trial.Complete ? Jade : Gold);
        Caption(sheet, FloorTrial.Reward, 39, 776, 1035, 35, 19, Muted);

        int level = page.Ego ? 0 : _state.Next;
        bool mark = !page.Ego && !_state.Offer(_floor, level).Contains(page);
        if (_state.CanBorrow(_floor, page, level, mark))
            ActionButton(sheet, "ReadBorrow", mark ? "使用书签指定借阅" : "借阅这张书页", 1154, 741, 359, 61,
                () => Submit(page, level, mark), true, 22, color);
        else
            ActionButton(sheet, "ReadBack", "返回书架", 1154, 741, 359, 61, Back, true);
    }
}
