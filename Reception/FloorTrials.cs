using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.Models;
using T2Mod.Cards;
using T2Mod.Powers;

namespace T2Mod.Reception;

internal readonly record struct FloorTrial(string Goal, int Current, int Target)
{
    internal bool Complete => Current >= Target;
    internal string Label => $"{Goal}   {Math.Min(Current, Target)} / {Target}";
    internal const string Reward = "完成课题后，从情感 3 级起可在全部 5 张楼层 E.G.O 中任选一张。";
}

// 从第一幕开始记录，第一次借阅前的行动也算进度。只改候选范围，不多发牌或改变伤害。
internal sealed class FloorTrials
{
    private readonly HashSet<ModelId> _distinct = [];
    private readonly HashSet<ModelId> _debuffs = [];
    private readonly HashSet<ModelId> _powers = [];
    private int _burn;
    private int _hits;
    private int _bleed;
    private int _blocked;
    private int _breakdowns;
    private int _best;
    private int _extraDraws;

    internal FloorTrial For(LibraryFloor floor) => floor.Name switch
    {
        "综合层" => new("打出不同名称的牌", _distinct.Count, 5),
        "历史层" => new("给敌人累计施加烧伤", _burn, 6),
        "科技层" => new("用攻击累计打穿格挡", _hits, 5),
        "文学层" => new("给敌人累计施加流血", _bleed, 9),
        "艺术层" => new("用格挡抵消敌方攻击伤害", _blocked, 12),
        "自然科学层" => new("打出崩坏书页", _breakdowns, 2),
        "语言层" => new("单段攻击造成生命伤害", _best, 18),
        "社会科学层" => new("在常规抽牌外额外抽牌", _extraDraws, 3),
        "哲学层" => new("给敌人施加不同的负面状态", _debuffs.Count, 3),
        "宗教层" => new("打出不同名称的能力牌", _powers.Count, 2),
        _ => throw new ArgumentOutOfRangeException(nameof(floor)),
    };

    internal void Played(CardModel card)
    {
        _distinct.Add(card.Id);
        if (card.Type == CardType.Power) _powers.Add(card.Id);
        if (card is LibraryAbnormalityBook { IsBreakdown: true } or
            JudgementBook or BloodObsessionBook or SeventhBulletBook) _breakdowns++;
    }

    internal void Inflicted(PowerModel power, int amount)
    {
        if (power.Type == PowerType.Debuff) _debuffs.Add(power.Id);
        if (power is BurnPower) _burn += amount;
        if (power is BleedPower) _bleed += amount;
    }

    internal void Hit(int damage)
    {
        _best = Math.Max(_best, damage);
        _hits++;
    }

    internal void Blocked(int amount) => _blocked += amount;
    internal void Drew() => _extraDraws++;
}
