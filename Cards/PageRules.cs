namespace T2Mod.Cards;

public enum PageStyle { Normal, Ranged, Summation, Individual }

[Flags]
public enum PageSetting
{
    None = 0,
    Exhaust = 1 << 0,
    Ethereal = 1 << 1,
    ExhaustOnDiscard = 1 << 2,
    CounterOnly = 1 << 3,
    ChargeGate = 1 << 4,
    EmotionGate = 1 << 5,
    BladeStage = 1 << 6,
    TurnThree = 1 << 7,
    Ammo = 1 << 8,
    FixedCost = 1 << 9,
    EnergyMaxCost = 1 << 10,
    EmotionDiscount = 1 << 11,
    CombatDiscount = 1 << 12,
    InjuryDiscount = 1 << 13,
    CopyDiscount = 1 << 14,
    Furioso = 1 << 15,
    Fabric = 1 << 16,
    NeutralFrame = 1 << 17,
    Unmodified = 1 << 18,
    EgoRecharge = 1 << 19,
}

public enum PageDieKind { Slash, Blunt, Pierce, Guard, Evade }
public enum PageTiming { Use, Start, Roll, Hit, Win, Lose, Defend, Kill, End, Discard }
public enum PageRecipient { Self, Enemy, Allies, Enemies, Ally, RandomEnemy }
internal enum PageResultContext { Attack, Defense, CounterDefense, Mass }

public enum PageCondition
{
    Always, Unique, Emotion, EnemyBurn, EnemySmoke, EnemyTremor, EnemyParalyzed, EnemyDefends,
    LowHealth, EnemyLowHealth, Spent, Fast, Faster, Focused, HandSize, Marked, PreviousHit,
    Resonated, TotalDamage, Discarded, EmptyHand, EnemyStaggered, SteadyOwner,
}

public enum PageAction
{
    Ammo, AmmoBuff, Bind, Bleed, BleedBonus, BleedBoost, BleedFromSmoke, BluntStagger, BorrowAttack,
    Boundary, Brittle, Burn, BurnBoost, Charge, Cleanse, Contract, CopyFirstDie, CopyHighest,
    Corrosion, Create, CreateFree, CreateFreeNext, DieBonus, Directive, DiscardAll, DiscardAmmo,
    DiscardBonus, DiscardCopies, DiscardLow, DiscardRandom, DiscountCopies, DiscountNamed,
    DoubleStrength, Draw, EchoDamage, Emotion, EmotionBonus, EmotionBurn, EmptyCharge, Energy,
    EnergyDebt, ExploitDefense, FetchCopies, Followup, Formation, Fragile, Guard, GuardFollowup,
    HandBonus, HandDiscount, Heal, HealFromBleed, Interrupt, InvokeTrigram, LastBonus, LiberateBlade, LifeSteal,
    LoseEnergy, Mark, Multiply, NextBonus, PageBonus, Paralyze, PierceBoost, Pressure, PuppetThread,
    Quench, RedMist, Repeat, RepeatChance, ResonanceBonus, Seal, SelfDamage, SetTremor, SkipDice,
    SlashBleed, SlashBoost, Smoke, SpeedDamage, SpendCharge, SpendSmoke, Spirit, Stagger, Steady,
    TempDexterity, TempStrength, Tempo, Tenacity, Tremor, Trigram, TrueDamage, TuneResonance,
    WarpBonus, Weak,
    AbnormalitySpell, AllyBonus, BankRolls, BorrowedLife, DiscountRandom, EndSynchronization,
    EnemyEmotion, FinalRevelation, FuneralEcho, GiftTrap, HandTax, HarmonyCost, HealPerOpponent,
    MaxHpDamage, PowerSeal, PreserveBleed, PurgeBuffs, RandomAfflictions, ReadOpponent, ReleaseRolls,
    SacrificeHp, StaggerPercent, Synchronize, TeamDrawOnce, TeamEnergyOnce, WorsenIntent,
}

public readonly record struct PageRule(PageTiming Timing, PageAction Action, int Amount,
    PageRecipient Recipient = PageRecipient.Self, int Delay = 0, int Repeat = 1,
    PageCondition Condition = PageCondition.Always, int Threshold = 0);

public readonly record struct PageDie(PageDieKind Kind, int Amount, int Upgrade, bool Counter,
    int Low, int High, PageRule[] Rules)
{
    public bool IsAttack => Kind is PageDieKind.Slash or PageDieKind.Blunt or PageDieKind.Pierce;
}

internal static class PageRuleText
{
    internal static string DieName(PageDieKind kind) => kind switch
    {
        PageDieKind.Slash => "斩击",
        PageDieKind.Blunt => "打击",
        PageDieKind.Pierce => "突刺",
        PageDieKind.Guard => "招架",
        PageDieKind.Evade => "闪避",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    internal static string Timing(PageTiming timing, PageResultContext style) => (timing, style) switch
    {
        (PageTiming.Start, _) => "出牌后、伤害与格挡结算前，",
        (PageTiming.Hit, _) => "每段打穿格挡时，",
        (PageTiming.Win, PageResultContext.Mass) => "群攻对该目标拼赢时，",
        (PageTiming.Lose, PageResultContext.Mass) => "群攻对该目标未拼赢时，",
        (PageTiming.Win or PageTiming.Defend, PageResultContext.CounterDefense) => "这颗防御反击触发时，",
        (PageTiming.Win or PageTiming.Defend, PageResultContext.Defense) => "这段实际获得格挡时，",
        (PageTiming.Lose, PageResultContext.Defense) => "这段未获得格挡时，",
        (PageTiming.Win, _) => "这一骰至少一段打穿格挡时，",
        (PageTiming.Lose, _) => "这一骰各段都未打穿格挡时，",
        (PageTiming.Kill, _) => "击杀时，",
        (PageTiming.End, _) => "本牌结算结束时，",
        (PageTiming.Discard, _) => "被弃置时，",
        _ => "",
    };

    internal static string Describe(PageRule rule, string? number = null, bool withTiming = true,
        PageResultContext style = PageResultContext.Attack)
    {
        int amount = rule.Amount;
        string n = number ?? Math.Abs(amount).ToString();
        string target = rule.Recipient switch
        {
            PageRecipient.Allies => "所有友方",
            PageRecipient.Enemies => "所有敌人",
            PageRecipient.Ally => "随机友方",
            PageRecipient.RandomEnemy => "随机敌人",
            PageRecipient.Enemy => "目标",
            _ => "自己",
        };
        string effect = rule.Action switch
        {
            PageAction.Ammo => $"装填 {n} 张子弹",
            PageAction.AmmoBuff => $"装填{(amount == 1 ? "彻甲" : amount == 2 ? "冰封" : "烧夷")}弹效果",
            PageAction.Bind => Status("束缚"),
            PageAction.Bleed => Status("流血"),
            PageAction.BleedBonus => $"按目标最多 {PageCombat.MaxBleedDamageStacks} 层流血计算，每层使此骰威力提高 {n}",
            PageAction.BleedBoost => $"本回合施加的流血额外增加 {n} 层",
            PageAction.BleedFromSmoke => $"目标每 {n} 层烟气额外获得 1 流血",
            PageAction.BluntStagger => $"本回合打击骰命中额外施加 {n} 混乱",
            PageAction.BorrowAttack => "借用手中另一张攻击牌的伤害作为首段加成",
            PageAction.Boundary => $"赌上生死，骰出最高点时威力提高 {n}",
            PageAction.Brittle => Status("破绽"),
            PageAction.Burn => Status("烧伤"),
            PageAction.BurnBoost => $"本回合施加的烧伤额外增加 {n} 层",
            PageAction.Charge => Status("充能"),
            PageAction.Cleanse => "将自身负面状态减半",
            PageAction.Contract => $"签订合同。要求{ContractName(amount)}。回合结束时结算。达成后下回合获得 1 能量和 6 格挡，失败则少 1 能量",
            PageAction.CopyFirstDie => "追加一次本页的首段攻击",
            PageAction.CopyHighest => "复制手中费用最高的一张牌到手牌",
            PageAction.Corrosion => Status("腐蚀"),
            PageAction.Create => $"将「{ReferenceName(amount)}」加入手牌",
            PageAction.CreateFree => $"将一张免费的「{ReferenceName(amount)}」加入手牌",
            PageAction.CreateFreeNext => $"下回合将一张免费的「{ReferenceName(amount)}」加入手牌",
            PageAction.DieBonus => $"此骰威力提高 {n}",
            PageAction.Directive => "随机获得 5 守护、3 迅捷或 3 临时力量中的一项",
            PageAction.DiscardAll => "弃置其余所有手牌",
            PageAction.DiscardAmmo => $"弃置至多 {n} 张子弹",
            PageAction.DiscardBonus => $"每弃置 1 张牌使本页威力提高 {n}",
            PageAction.DiscardCopies => "弃置另一张同名牌",
            PageAction.DiscardLow => $"弃置 {n} 张费用最低的牌",
            PageAction.DiscardRandom => $"随机弃置 {n} 张牌",
            PageAction.DiscountCopies => $"其余同名牌本场战斗费用降低 {n}",
            PageAction.DiscountNamed => $"手中「{ReferenceName(amount)}」费用降低 1",
            PageAction.DoubleStrength => "此骰额外受到一份力量加成",
            PageAction.Draw => $"抽 {n} 张牌",
            PageAction.EchoDamage => $"追加相当于未格挡伤害 {n}% 的伤害",
            PageAction.Emotion => PageRuntime.EmotionRules == null ? $"收集 {n} 枚情感硬币" : $"收集 {n} 枚正面情感硬币",
            PageAction.EmotionBonus => $"每两级情感使本页威力提高 {n}",
            PageAction.EmotionBurn => "按自身情感等级施加烧伤",
            PageAction.EmptyCharge => "消耗全部充能",
            PageAction.Energy => $"获得 {n} 点能量",
            PageAction.EnergyDebt => $"下回合少获得 {n} 点能量",
            PageAction.ExploitDefense => $"对防御意图的敌人，威力提高 {n}",
            PageAction.FetchCopies => $"从抽牌堆将至多 {n} 张同名牌置入手中",
            PageAction.Followup => $"若击杀或打晕目标，转向另一敌人追击，最多 {n} 次",
            PageAction.Formation => $"计入本回合已打出的不同联合书页，含这一张。每种使你{(amount == 1 ? "本页每骰威力提高 3" : amount == 2 ? "获得 3 守护" : "获得 2 临时力量")}",
            PageAction.Fragile => Status("易损"),
            PageAction.Guard => Status("守护"),
            PageAction.GuardFollowup => "若本牌实际给予过招架或闪避格挡，对首个敌人追加 8 点突刺",
            PageAction.HandBonus => $"每张其余手牌使{(rule.Timing == PageTiming.Roll ? "此骰" : "本页")}威力提高 {n}",
            PageAction.HandDiscount => $"手中牌本回合费用降低 {n}",
            PageAction.Heal => $"{target}回复 {n} 点生命",
            PageAction.HealFromBleed => $"目标每有 1 层流血，回复 {n} 点生命，最多回复 8",
            PageAction.Interrupt => "作废目标当前行动",
            PageAction.InvokeTrigram => $"再次结算当前卦象。{TrigramEffect(1)}。{TrigramEffect(2)}。{TrigramEffect(3)}。{TrigramEffect(4)}。没有卦象时获得 2 迅捷",
            PageAction.LastBonus => $"最后一骰威力提高 {n}",
            PageAction.LiberateBlade => "获得剑刃解放，本场战斗的能量上限加 1",
            PageAction.LifeSteal => $"回复未格挡伤害 {n}% 的生命",
            PageAction.LoseEnergy => $"失去 {n} 点能量",
            PageAction.Mark => Status("集火"),
            PageAction.Multiply => $"此骰伤害提高 {n}%",
            PageAction.NextBonus => $"下一骰威力提高 {n}",
            PageAction.PageBonus => $"本页骰子威力{(amount < 0 ? "降低" : "提高")} {n}",
            PageAction.Paralyze => Status("麻痹"),
            PageAction.PierceBoost => $"本回合突刺骰威力提高 {n}",
            PageAction.Pressure => style == PageResultContext.Mass ? $"此骰群攻拼点值提高 {n}" : $"此骰威力提高 {n}",
            PageAction.PuppetThread => "用傀儡线保护一名友方，阻止一次失去生命",
            PageAction.Quench => $"移除自身至多 {n} 层烧伤",
            PageAction.RedMist => $"展现殷红迷雾 E.G.O，本场每段攻击伤害提高 {n}",
            PageAction.Repeat => $"此骰重复 {n} 次",
            PageAction.RepeatChance => $"每次有 50% 概率追加同一段攻击，失败即停止，最多追加 {n} 次",
            PageAction.ResonanceBonus => $"共振时本页威力提高 {n}",
            PageAction.Seal => Status("封印"),
            PageAction.SelfDamage => $"自身失去 {n} 点生命",
            PageAction.SetTremor => $"把目标震颤设为 {n} 层",
            PageAction.SkipDice => $"跳过接下来 {n} 颗骰子",
            PageAction.SlashBleed => $"本回合斩击命中使敌人下回合额外获得 {n} 流血",
            PageAction.SlashBoost => $"本回合斩击骰威力提高 {n}",
            PageAction.Smoke => Status("烟气"),
            PageAction.SpeedDamage => $"取你的速度加上目标束缚层数再减 3，最低取 0。每点使本页威力提高 {n}",
            PageAction.SpendCharge => $"消耗 {n} 层充能",
            PageAction.SpendSmoke => $"消耗 {n} 层烟气",
            PageAction.Spirit => Status("妖灵"),
            PageAction.Stagger => Status("混乱"),
            PageAction.Steady => $"移除至多 {amount * 3} 混乱并获得 {n} 格挡",
            PageAction.TempDexterity => Status(amount < 0 ? "临时敏捷流失" : "临时敏捷"),
            PageAction.TempStrength => Status(amount < 0 ? "临时力量流失" : "临时力量"),
            PageAction.Tempo => Status("迅捷"),
            PageAction.Tenacity => $"获得 {n} 回合坚韧",
            PageAction.Tremor => Status("震颤"),
            PageAction.Trigram => TrigramEffect(amount),
            PageAction.TrueDamage => $"追加 {n} 点无视格挡的伤害",
            PageAction.TuneResonance => "本回合目标有至少 4 震颤即可触发共振",
            PageAction.WarpBonus => "每消耗 1 层充能，本页威力提高 1",
            PageAction.Weak => Status("虚弱"),
            PageAction.AbnormalitySpell => amount switch
            {
                1100006 => "结束你的回合。下一回合恢复记录的生命、清除混乱并补满能量",
                1100011 => "消耗其余手牌。以后每回合按消耗张数获得临时力量与敏捷",
                1100012 => "失去当前生命的 15%，对所有敌人施加 5 束缚",
                1100013 => "失去当前生命的 10%，获得 5 迅捷（普通攻击每段 +2 伤害）",
                1100014 => "获得最高 25 守护并结束你的回合。下一回合回复最大生命的 40%，至多 48",
                1100015 => "作废目标行动。本回合前两次打穿其格挡时，攻击者各获得 1 能量",
                1100016 => "其余手牌本回合费用变为 0",
                1100017 => "失去当前生命的 5%，获得 1 能量",
                1100018 => "失去当前生命的 5%，本回合攻击命中额外施加 6 混乱",
                1100019 => "为生命比例最低的玩家回复 6，并给予 2 临时敏捷。降临后改用圣洗效果",
                1100020 => "为生命比例最低的玩家回复 12，并给予 3 临时敏捷",
                1100023 => "获得 6 临时力量和 6 守护",
                1100024 => "抽 4 张牌，使两张最高费手牌本回合降 2 费",
                1100025 => "回复 11 生命，本回合每段攻击伤害提高 5",
                1100026 => "全体友方各获得 15 格挡与 2 能量",
                1100027 => "消耗费用最高的手牌，替换为一张免费的同类型稀有牌",
                _ => throw new ArgumentOutOfRangeException(nameof(rule)),
            },
            PageAction.AllyBonus => $"每名存活友方使此骰威力提高 {n}",
            PageAction.BankRolls => $"此骰没有独立伤害，将这里的威力乘以 {n} 存入最后一骰",
            PageAction.BorrowedLife => "为每名存活友方给予 1 缓冲和 5 守护。每名已倒下的友方使所有敌人各受到 15 点无视格挡伤害",
            PageAction.DiscountRandom => $"随机 {n} 张手牌本回合降 1 费",
            PageAction.EndSynchronization => "下一幕解除同化",
            PageAction.EnemyEmotion => $"按目标情感或幕数为此骰提高威力，最多 {amount * 5}",
            PageAction.FinalRevelation => "全队回复 30 生命并清除减益。打断所有敌人，并各造成 42 点无视格挡伤害",
            PageAction.FuneralEcho => $"随机追加 {n} 点伤害或混乱",
            PageAction.GiftTrap => "送出会在两幕后引爆的礼物，本页首次命中获得一张免费的「礼物」",
            PageAction.HandTax => $"你的攻击和技能费用提高 {n}",
            PageAction.HarmonyCost => $"使随机友方承受 {n} 混乱，下一回合获得 1 临时力量",
            PageAction.HealPerOpponent => $"每有一名存活敌人，回复 {n} 生命",
            PageAction.MaxHpDamage => $"追加目标最大生命 {n}% 的伤害，最多 50",
            PageAction.PowerSeal => "目标本回合的攻击忽略其力量修正",
            PageAction.PreserveBleed => "目标本回合的流血在攻击结算后保留",
            PageAction.PurgeBuffs => "移除目标的力量、敏捷及守护",
            PageAction.RandomAfflictions => $"随机施加 {n} 层麻痹、虚弱、束缚、破绽或易损之一",
            PageAction.ReadOpponent => $"取目标单段攻击意图增加本页威力，最高 {n}",
            PageAction.ReleaseRolls => "将之前储存的威力汇入这一击",
            PageAction.SacrificeHp => $"失去当前生命的 {n}%",
            PageAction.StaggerPercent => $"施加剩余混乱阈值 {n}% 的混乱",
            PageAction.Synchronize => $"同化为{(amount == 1 ? "魔弹射手" : amount == 2 ? "小红帽雇佣兵" : "白夜")}，持续三幕，每幕获得同化书页",
            PageAction.TeamDrawOnce => $"本页的首次命中让每名友方抽 {n} 张",
            PageAction.TeamEnergyOnce => $"本页的首次命中让每名友方获得 {n} 能量",
            PageAction.WorsenIntent => $"以 {n} 层麻痹压低对手的下一段攻击",
            _ => throw new ArgumentOutOfRangeException(nameof(rule)),
        };
        string condition = rule.Condition switch
        {
            PageCondition.Unique => "若处于独一，",
            PageCondition.Emotion => $"若情感至少 {rule.Threshold} 级，",
            PageCondition.EnemyBurn => $"若目标有至少 {rule.Threshold} 烧伤，",
            PageCondition.EnemySmoke => $"若目标有至少 {rule.Threshold} 烟气，",
            PageCondition.EnemyTremor => $"若目标有至少 {rule.Threshold} 震颤，",
            PageCondition.EnemyParalyzed => "若目标已麻痹，",
            PageCondition.EnemyDefends => "若目标有防御意图，",
            PageCondition.LowHealth => $"若生命不高于 {rule.Threshold}%，",
            PageCondition.EnemyLowHealth => $"若目标生命不高于 {rule.Threshold}%，",
            PageCondition.Spent => $"若已消耗至少 {rule.Threshold} 层资源，",
            PageCondition.Fast => $"若速度达到 {rule.Threshold}，",
            PageCondition.Faster => "若你快于目标，",
            PageCondition.Focused => "若命中首选敌人，",
            PageCondition.HandSize => $"若至少有 {rule.Threshold} 张其余手牌，",
            PageCondition.Marked => "若目标已有集火，",
            PageCondition.PreviousHit => "若上一骰命中，",
            PageCondition.Resonated => "若触发共振，",
            PageCondition.TotalDamage => $"若打穿格挡的总伤害至少为 {rule.Threshold}，",
            PageCondition.Discarded => rule.Threshold > 1 ? $"若弃置了 {rule.Threshold} 张牌，" : "若弃置了牌，",
            PageCondition.EmptyHand => "若手中没有其他牌，",
            PageCondition.EnemyStaggered => "若目标眩晕或混乱过半，",
            PageCondition.SteadyOwner => "若自身混乱未超过一半，",
            _ => "",
        };
        string delay = rule.Repeat > 1
            ? rule.Delay == 0 ? $"现在及其后 {rule.Repeat - 1} 回合" : $"接下来 {rule.Repeat} 回合"
            : rule.Delay > 0 ? "下回合开始时" : "";
        string timing = withTiming ? Timing(rule.Timing, style) : "";
        return timing + condition + delay + effect;

        string Status(string status) => amount < 0
            ? $"移除{target} {n} 层{status}"
            : $"{target}获得 {n} 层{status}";
    }

    internal static string ReferenceName(int id) => id switch
    {
        401007 => "精美面料", 511005 => "起势动作", 512006 => "断汝筋骨",
        508010 => "燃烧一击", 605009 => "剑刃解放-Ⅱ", 605010 => "剑刃解放-Ⅲ",
        601014 => "燎原烈火", 705022 => "焦灼死灰", 707001 => "共振调节",
        616007 => "一点突破", 701021 => "乾", 701022 => "坤", 701023 => "坎", 701024 => "離",
        _ => LibrarySpecialRegistry.Name(id) ?? throw new ArgumentOutOfRangeException(nameof(id), id, "书页引用没有名称"),
    };

    internal static string Applied(PageRule rule) =>
        Describe(rule with { Condition = PageCondition.Always, Recipient = PageRecipient.Self },
            withTiming: false);

    internal static string TrigramEffect(int trigram) => trigram switch
    {
        1 => "乾令本回合每段攻击伤害提高 4（升级后 6），并抽 2 张",
        2 => "坤给予 12 格挡（升级后 16），并使受到的伤害降低 45%（升级后 60%），持续到下回合开始",
        3 => "坎给予 3 迅捷（升级后 4）及 1 点下回合能量",
        4 => "離给所有敌人 4 烧伤（升级后 6），且本回合你每次施加的烧伤增加 2（升级后 3）",
        _ => throw new ArgumentOutOfRangeException(nameof(trigram)),
    };

    internal static string ContractName(int contract) => contract switch
    {
        1 => "本回合打出过实际费用不同于标称费用的牌",
        2 => "回合结束时手中有至少两种不同费用的牌",
        3 => "本回合用招架或闪避实际获得过格挡",
        4 => "回合结束时拥有至少 1 点力量，临时增加的力量也计入",
        5 => "回合结束时情感等级达到 2",
        _ => throw new ArgumentOutOfRangeException(nameof(contract)),
    };
}
