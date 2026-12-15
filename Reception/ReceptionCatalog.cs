using System.Text.RegularExpressions;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;

namespace T2Mod.Reception;

internal sealed record ShelfPage(string Key, int Tier, bool Breakdown, int Rate, CardModel Card)
{
    internal bool Ego => Tier == 0;
    internal string Grade => Tier switch { 1 => "Ⅰ", 2 => "Ⅱ", 3 => "Ⅲ", _ => "E.G.O" };
    internal string Kind => Ego ? "E.G.O" : (Breakdown ? "崩坏 " : "觉醒 ") + Grade;
    internal int Cost => Card.EnergyCost.Canonical;
    internal int FirstCost => Ego ? Math.Min(3, Cost) : Cost;

    // 直接读取生效数值，略去牌面已给出的阶位和富文本格式。
    internal string Description => Regex.Replace(Card.GetDescriptionForPile(PileType.None),
        @"\[[^\]]+\]|\n[^\n]+层 · (?:觉醒|崩坏) [123]$", "").Trim();

    // 通用拼点公式、回充和费用见战斗状态和手牌。保留各段独立效果及清算的行动中断。
    internal string ChoiceText
    {
        get
        {
            if (!Ego) return Description;
            // 和弦的三个攻击段带有相同的命中效果，合并说明并从卡面提取数值。
            if (Key == "910013")
            {
                var vals = Regex.Matches(Description, @"(?:突刺|斩击) (\d+)").Select(m => m.Groups[1].Value).ToArray();
                if (vals.Length == 3)
                    return $"突刺 {vals[0]}、突刺 {vals[1]}、斩击 {vals[2]}。两段突刺每次各有 50% 概率重复，失败即停，各至多追加 2 次。" +
                           "每段打穿格挡使随机友方承受 1 混乱，下回合获得 1 临时力量。击杀时全队获得 3 临时力量。";
            }
            var lines = Description.Split('\n').Select(line => line.Trim() switch
            {
                var s when s.StartsWith("清算逐敌") => "群攻清算，拼赢后作废敌方行动。",
                var s when s.StartsWith("交锋逐敌") => "群攻交锋，每段分别拼点。",
                var s when s.StartsWith("消耗后收集") || s == "消耗。" => "",
                var s => s
            });
            return string.Join("", lines);
        }
    }
}

internal sealed record LibraryFloor(string Name, ShelfPage[] Pages)
{
    internal FloorTheme Theme => ReceptionCatalog.Themes[Name];
    internal int Index => Array.IndexOf(ReceptionCatalog.Floors, this);
}

internal sealed record FloorTheme(string Hue, string Focus, string Motto);

internal static partial class ReceptionCatalog
{
    // ModelDb.Init 结束前不可索取模型。到选角时再构建目录。
    private static readonly Lazy<LibraryFloor[]> Catalog = new(Build);
    internal static LibraryFloor[] Floors => Catalog.Value;

    internal static readonly Dictionary<string, FloorTheme> Themes = new()
    {
        ["综合层"] = new("e6d5bb", "复制 · 变费 · 钉与锤", "把对手的招式记在纸上，再把最后一句改成自己的。"),
        ["历史层"] = new("f2a565", "烧伤 · 记忆 · 反伤", "把旧日的灰烬留在页缝里。等一阵风，等一点火。"),
        ["科技层"] = new("c1a0ee", "打击 · 混乱 · 魔弹", "把每一声枪响编号。第七行，留给扣动扳机的人。"),
        ["文学层"] = new("f79380", "斩击 · 流血 · 缠缚", "有人在书里夹了一双红鞋。读得越快，舞步就越急。"),
        ["艺术层"] = new("91d4aa", "回复 · 回响 · 乐章", "即使灯光熄灭，最后一个音也会在大厅里徘徊。"),
        ["自然科学层"] = new("f4d66c", "魔法少女 · 虚无", "四个女孩曾各自许下一个愿望。第五个座位一直空着。"),
        ["语言层"] = new("ef786f", "猎杀 · 吸血 · 尸山", "狼和猎人争了一夜。黎明时，雪地上只剩一行脚印。"),
        ["社会科学层"] = new("83c9ed", "弃牌 · 归家 · 礼物", "沿着有灯的那条路走。有人会记得给你留一个位置。"),
        ["哲学层"] = new("ebc56f", "罪孽 · 审判 · 终末鸟", "为了阻止怪兽走进森林，三只鸟决定合为一体。"),
        ["宗教层"] = new("bccce0", "洗礼 · 赎罪 · 同化", "钟敲过十二下。门外还有一位来宾在等候。"),
    };
}
