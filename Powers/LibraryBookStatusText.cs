using MegaCrit.Sts2.Core.Models;
using T2Mod.Cards;

namespace T2Mod.Powers;

internal static class LibraryBookStatusText
{
    internal static string Progress(OpenBook entry)
    {
        var details = new List<string>();
        var rules = entry.Source.Rules;
        for (int i = 0; i < rules.Count; i++)
        {
            var rule = rules[i];
            var action = rule.Condition == BookCondition.BaptismCard ? "普通技能、洗礼或圣洗" : Effect(rule.Effect, rule.Amount);
            if (rule.Every > 1 && !(rule.Limit < 0 && entry.TotalUses[i] >= -rule.Limit))
                details.Add($"{action} · {Moment(rule.Moment)} {entry.Progress[i] % rule.Every}/{rule.Every}");
            if (rule.Effect is BookEffect.WoundRally or BookEffect.Petal or BookEffect.WolfClaw or BookEffect.TimberHeart)
                details.Add($"{action} · 累计生命伤害 {entry.Progress[i]}/{rule.Threshold}");
            if (rule.Limit > 0)
                details.Add(rule.Chance == 100
                    ? $"{action} · 本回合已触发 {entry.TurnUses[i]}/{rule.Limit} 次"
                    : $"{action} · 本回合已判定 {entry.Attempts[i]}/{rule.Limit} 次，成功 {entry.TurnUses[i]} 次");
            if (rule.Limit < 0)
                details.Add($"{action} · 本场已触发 {entry.TotalUses[i]}/{-rule.Limit} 次");
        }
        if (entry.Awakened) details.Add("已达到觉醒条件。");
        if (entry.Focus != null)
        {
            string name = entry.Focus.Name;
            if (entry.Threats.TryGetValue(entry.Focus, out int damage))
                details.Add($"当前标记：{name}（这一幕对你造成 {damage} 点生命伤害）");
            else
                details.Add($"当前标记：{name}" + (entry.Focus.IsAlive ? "" : "（已倒下）"));
        }
        if (entry.ChainTarget is { } chain)
            details.Add($"连续命中的目标：{chain.Name}");
        if (entry.RouteIndex < entry.Route.Count)
            details.Add("依次攻击：" + string.Join(" → ", entry.Route.Select((creature, i) =>
                (i == entry.RouteIndex ? "【" : "") + creature.Name + (i == entry.RouteIndex ? "】" : ""))));
        if (entry.Friend is { } friend)
        {
            int left = Math.Max(0, entry.FriendTurn + 2 - (entry.Source.Owner.PlayerCombatState?.TurnNumber ?? 0));
            details.Add($"带小伙伴的牌：「{Title(friend)}」。{left} 回合后过期，届时消耗这张牌并失去 5 生命。");
        }
        if (entry.MarkedCards.Count > 0)
            details.Add("剩余带卵石的牌：" + string.Join("、", entry.MarkedCards.Select(Title)));
        if (entry.Memory is { } memory && ModelDb.GetByIdOrNull<CardModel>(memory) is { } remembered)
            details.Add($"幸福标记：「{Title(remembered)}」");
        if (entry.Marks.Count > 0)
            details.Add("火柴标记：" + string.Join("、", entry.Marks.Select(id =>
                ModelDb.GetByIdOrNull<CardModel>(id) is { } card ? Title(card) : id.Entry)));
        if (rules.Any(rule => rule.Effect == BookEffect.Expression) || entry.ExpressionCard != null)
            details.Add($"当前攻击修正：每段 {entry.Expression:+0;-0;0}" +
                (entry.ExpressionCard == null ? " 点伤害。" : $" 点伤害，仅限「{Title(entry.ExpressionCard)}」。"));
        AddSpecialProgress(entry, details);
        if (details.Count == 0)
            details.Add(rules.All(rule => rule.Moment == BookMoment.Apply)
                ? "展开时的效果已结算，产生的持续效果会各自显示。"
                : "本场战斗中有效。");
        return string.Join("\n", details.Distinct());
    }

    private static void AddSpecialProgress(OpenBook entry, List<string> details)
    {
        string? line = entry.Source.Key switch
        {
            "ApocalypseBird_LongArm" => $"本场已阻止 {entry.Source.Owner.Creature.GetPower<LibraryLongArmPower>()?.Prevented ?? 0} 次原版减益。人工制品不会因此消耗。",
            "Mountain_Vomit" when entry.Count == 0 => "尚未吞食，下一回合抽牌后再尝试。",
            "HappyTeddyBear_Memory" when entry.Memory == null => "尚未标记，下一回合抽牌后再尝试。",
            "BigBadWolf_Eat" => "普通攻击分目标记录第一段。被完全挡住也会用掉该段加成。",
            "ScorchedGirl_Ashes" => $"火苗 {entry.Count} 点，当前标记牌每段伤害 +{entry.Count}。",
            "HappyTeddyBear_Hug" => $"下次继续命中当前目标时，施加 10 混乱的概率为 {Math.Min(95, 25 + entry.Count * 10)}%。",
            "BlackSwan_Family" => $"下回合开始获得 {Math.Max(0, entry.Source.Rules.First(r => r.Effect == BookEffect.Nettle).Amount - entry.Count)} 守护。",
            "SmallBird_Beak" => $"当前无伤加成：每段攻击伤害 +{Math.Min(10, entry.Count)}。",
            "Mountain_Eat" => $"已击杀 {entry.Count} 名敌人。每幕开始获得 {Math.Min(4, entry.Count)} 临时力量。",
            "Mountain_Vomit" => $"已吞食 {entry.Count} 张牌。每幕开始获得 {entry.Count} 守护与 {(entry.Count >= 3 ? 1 : 0)} 额外能量。",
            "ApocalypseBird_Apocalypse" => Fusion(entry, ("ApocalypseBird_BigEye", "巨目"),
                ("ApocalypseBird_SmallPeak", "小喙"), ("ApocalypseBird_LongArm", "长臂")),
            "NihilClown_fusion" => Fusion(entry, ("Greed_Eat", "贪婪"), ("QueenOfHatred_Snake", "憎恶"),
                ("KnightOfDespair_Despair", "绝望"), ("Angry_Angry", "愤怒")),
            _ => null,
        };
        if (line != null) details.Add(line);
    }

    private static string Fusion(OpenBook entry, params (string Key, string Name)[] required)
    {
        var owner = entry.Source.Owner.Creature;
        return "融合条件：" + string.Join("、", required.Select(requirement =>
            $"{requirement.Name}（{(LibraryBookPower.Has(owner, requirement.Key) ? "已展开" : "未展开")}）"));
    }

    private static string Title(CardModel card) => card.Title;

    internal static string Moment(BookMoment moment) => moment switch
    {
        BookMoment.Setback => "攻击被完全挡住或被敌人打伤",
        BookMoment.Attack => "打出攻击牌",
        BookMoment.Hit => "打穿格挡", BookMoment.Miss => "被格挡完全挡住",
        BookMoment.AfterHits => "同一张牌对该敌人打穿格挡的段数",
        BookMoment.Start => "回合开始", BookMoment.EnemyStart => "敌方回合开始",
        BookMoment.End => "回合结束", BookMoment.Play => "出牌",
        BookMoment.Kill => "击杀", BookMoment.Hurt => "失去生命",
        BookMoment.CounterConnected => "防御反击触发或进攻反击命中",
        BookMoment.Guarded => "实际获得招架或闪避格挡",
        _ => "触发次数",
    };

    internal static string Effect(BookEffect effect, int amount) => effect switch
    {
        BookEffect.ClawEdge => $"本回合普通攻击或斩击骰每段命中施加 {amount} 流血",
        BookEffect.Frail => $"获得 {amount} 脆弱",
        BookEffect.Vulnerable => $"施加 {amount} 易伤",
        BookEffect.CopyIntent => $"获得 {amount} 张免费模仿学习",
        BookEffect.Damage => $"造成 {amount} 点无视格挡伤害",
        BookEffect.AttackEdge => $"本回合每段攻击伤害 +{amount}",
        BookEffect.Awaken => "觉醒",
        BookEffect.Betray => $"作废一名敌人的行动，并向另一名敌人造成 {amount} 点无视格挡伤害",
        BookEffect.Bind => $"获得 {amount} 束缚",
        BookEffect.Bleed => $"获得 {amount} 流血",
        BookEffect.Block => $"获得 {amount} 格挡",
        BookEffect.Brittle => $"获得 {amount} 破绽",
        BookEffect.Burn => $"获得 {amount} 烧伤",
        BookEffect.BurnEdge => $"本回合攻击每段打穿格挡时施加 {amount} 烧伤",
        BookEffect.Cocoon => $"各获得 {amount} 束缚、麻痹和易损",
        BookEffect.Corrosion => $"获得 {amount} 腐蚀",
        BookEffect.Create => $"将「{PageRuleText.ReferenceName(amount)}」加入手牌",
        BookEffect.Despair => $"全队下回合获得 {amount} 临时力量和 2 迅捷，所有敌人立即获得 2 易损",
        BookEffect.Dexterity => $"获得 {amount} 本回合敏捷",
        BookEffect.DiscountHigh => $"最贵的非 X 费手牌本回合降 {amount} 费",
        BookEffect.Draw => $"抽 {amount} 张",
        BookEffect.EndTurn => "结束本回合",
        BookEffect.Energy => $"获得 {amount} 能量",
        BookEffect.Evade => $"下一段敌方攻击伤害减少 {amount}",
        BookEffect.FairyBite => $"呵护结束，失去 {amount} 生命",
        BookEffect.FairyCare => $"回复 {amount} 生命",
        BookEffect.Fatal => "失去全部生命",
        BookEffect.Filth => $"各获得 {amount} 束缚、易损、流血和麻痹",
        BookEffect.Fragile => $"获得 {amount} 易损",
        BookEffect.Frost => $"施加 {amount} 霜凌",
        BookEffect.Guard => $"获得 {amount} 守护",
        BookEffect.Heal => $"回复 {amount} 生命",
        BookEffect.HealPercent => $"回复 {amount}% 最大生命，至少 1，至多 12",
        BookEffect.Intruder => $"标记目标并施加 {amount} 虚弱",
        BookEffect.Lantern => $"目标获得 {amount} 集火，自身获得 {amount} 守护",
        BookEffect.LastFlame => $"造成 {amount} 点无视格挡伤害和 6 烧伤，自身失去 10 生命",
        BookEffect.LifeSteal => $"按实际伤害的 {amount}% 回复生命",
        BookEffect.Malice => $"对所有敌人造成自身已损失生命比例 × {amount} 的无视格挡伤害，至少 5",
        BookEffect.MaxDamage => $"造成目标最大生命 {amount}% 的无视格挡伤害，至少 1，至多 {(amount == 10 ? 16 : 35)}",
        BookEffect.Pain => $"失去 {amount} 生命",
        BookEffect.Paralyze => $"获得 {amount} 麻痹",
        BookEffect.Prank => $"以各 50% 的概率使该牌每段伤害 +{amount}，或每段 −2 且失去 4 生命",
        BookEffect.Rhythm => $"目标获得 1 临时力量和 {amount} 混乱",
        BookEffect.Seal => $"获得 {amount} 封印",
        BookEffect.Spring => $"对所有敌人施加 {amount} 混乱，下回合获得 {amount} 闪避",
        BookEffect.Stagger => $"获得 {amount} 混乱",
        BookEffect.StaggerEdge => $"本回合每段命中施加 {amount} 混乱",
        BookEffect.Steady => $"清除 {amount * 3} 混乱并获得 {amount} 格挡",
        BookEffect.Strength or BookEffect.WoundRally => $"获得 {amount} 本回合力量",
        BookEffect.Stun => "作废目标的当前行动",
        BookEffect.Tempo => $"获得 {amount} 迅捷（每 2 层普通攻击每段伤害 +1，至多 +2）",
        BookEffect.Weak => $"获得 {amount} 虚弱",
        BookEffect.Petal => $"回复 {amount} 生命，所有敌人获得 9 混乱",
        BookEffect.Umbrella => $"回复此次所受生命伤害的一半（向上取整），对攻击者施加该伤害 × {amount} 的混乱",
        BookEffect.Wisdom => $"随机弃置 1 张手牌并获得 {amount} 能量",
        BookEffect.WolfClaw => $"下回合获得 {amount} 闪避和 3 临时力量，普通攻击或斩击骰命中施加 2 流血",
        BookEffect.Wrath => $"失去 {amount} 生命，普通牌随机造成等量伤害，单体战斗书页随机改目标",
        BookEffect.TimberHeart => $"最贵两张手牌降 {amount} 费",
        _ => "该书页效果",
    };
}
