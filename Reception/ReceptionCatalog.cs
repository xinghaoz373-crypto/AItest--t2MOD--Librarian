using System.Text.RegularExpressions;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;

namespace T2Mod.Reception;

internal sealed record ShelfPage(string Key, int Tier, bool Breakdown, CardModel Card)
{
    internal bool Ego => Tier == 0;
    internal string Grade => Tier switch { 1 => "Ⅰ", 2 => "Ⅱ", 3 => "Ⅲ", _ => "E.G.O" };
    internal string Kind => Ego ? "E.G.O" : (Breakdown ? "崩坏 " : "觉醒 ") + Grade;
    internal int Cost => Card.EnergyCost.Canonical;
    internal int FirstCost => Ego ? Math.Min(3, Cost) : Cost;

    // 直接使用卡面数值。弹窗自己显示楼层和阶位，移除重复的尾注和富文本标签。
    internal string Description => Regex.Replace(Card.GetDescriptionForPile(PileType.None),
        @"\[[^\]]+\]|\n[^\n]+层 · (?:觉醒|崩坏) [123]$", "").Trim();

    // 候选卡先显示独有效果。完整规则和实时群攻门槛都放在详阅里。
    internal string Summary
    {
        get
        {
            string text = Description;
            if (!Ego) return text;
            string[] lines = text.Split('\n');
            string prefix = text.StartsWith("清算逐敌") ? "清算  /  " : text.StartsWith("交锋逐敌") ? "交锋  /  " :
                text.StartsWith("远程攻击命中") ? "远程  /  " : "";
            var effects = lines.Skip(prefix.Length > 0 ? 1 : 0)
                .Where(line => line.Trim() != "消耗。" && !line.StartsWith("消耗后收集"));
            string result = string.Join("\n", effects);
            return result.Length == 0 ? text : prefix + result;
        }
    }
}

internal sealed record LibraryFloor(string Name, ShelfPage[] Pages)
{
    internal FloorTheme Theme => ReceptionCatalog.Themes[Name];
    internal ShelfPage[] Route => Theme.Route.Select(key => Pages.Single(page => page.Key == key)).ToArray();
    internal int Index => Array.IndexOf(ReceptionCatalog.Floors, this);
}

internal sealed record FloorTheme(string Hue, string Focus, string Motto, params string[] Route);

internal static partial class ReceptionCatalog
{
    // ModelDb.Init 结束前不可索取模型。仅在第一场司书战斗中构建目录。
    private static readonly Lazy<LibraryFloor[]> Catalog = new(Build);
    internal static LibraryFloor[] Floors => Catalog.Value;

    internal static readonly Dictionary<string, FloorTheme> Themes = new()
    {
        ["综合层"] = new("e6d5bb", "复制 · 变费 · 钉与锤", "把对手的招式记在纸上，再把最后一句改成自己的。"),
        ["历史层"] = new("f2a565", "烧伤 · 记忆 · 反伤", "把旧日的灰烬留在页缝里。等一阵风，等一点火。"),
        ["科技层"] = new("c1a0ee", "打击 · 混乱 · 魔弹", "把每一声枪响编号。第七行，留给扣动扳机的人。"),
        ["文学层"] = new("f79380", "斩击 · 流血 · 缠缚", "有人在书里夹了一双红鞋。读得越快，舞步就越急。"),
        ["艺术层"] = new("91d4aa", "回复 · 回响 · 乐章", "即使灯光熄灭，最后一个音也会在大厅里徘徊。"),
        ["自然科学层"] = new("f4d66c", "魔法少女 · 虚无", "四个女孩曾各自许下一个愿望。第五个座位一直空着。",
            "QueenOfHatred_Snake", "KnightOfDespair_Despair", "Greed_Eat", "Angry_Angry", "NihilClown_fusion"),
        ["语言层"] = new("ef786f", "猎杀 · 吸血 · 尸山", "狼和猎人争了一夜。黎明时，雪地上只剩一行脚印。"),
        ["社会科学层"] = new("83c9ed", "弃牌 · 归家 · 礼物", "沿着有灯的那条路走。有人会记得给你留一个位置。"),
        ["哲学层"] = new("ebc56f", "罪孽 · 审判 · 终末鸟", "为了阻止怪兽走进森林，三只鸟决定合为一体。",
            "ApocalypseBird_LongArm", "ApocalypseBird_BigEye", "ApocalypseBird_SmallPeak", "ApocalypseBird_Apocalypse"),
        ["宗教层"] = new("bccce0", "洗礼 · 赎罪 · 同化", "钟敲过十二下。门外还有一位来宾在等候。"),
    };
}
