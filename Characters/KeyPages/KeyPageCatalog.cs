namespace T2Mod.Characters.KeyPages;

internal sealed record KeyPage(int Id, string Title, int Chapter, string Grade, string Range,
    int OriginalHp, int OriginalPoise, int SpeedMin, int SpeedMax, int SpeedDice, int Light, int MaxLight,
    string[] BodyResists, string[] PoiseResists, int[] Innate, int[] ExclusiveCards)
{
    internal const int BaseHealth = 72;
    internal int MaxHp => BaseHealth + (Math.Clamp(OriginalHp, 30, 120) - 30) / 10;
    internal int OpeningBlock => Math.Clamp(1 + (OriginalPoise - 15) / 12, 1, 5);
    internal int SpeedBonus => SpeedMax >= 7 ? 1 : 0;
    internal int Protection => BodyResists.Count(resist => resist is "Endure" or "Resist" or "Immune") >= 2 ? 1 : 0;
    internal string RangeName => Range switch { "Range" => "远程专精", "Hybrid" => "近远皆可", _ => "近战" };
    internal string GradeName => Grade switch { "Unique" => "艺术", "Rare" => "限定", "Uncommon" => "精装", _ => "平装" };
    internal string ChapterName => KeyPageCatalog.Chapters[Chapter];

    internal string CombatSummary => $"生命上限 {MaxHp}，首回合获得 {OpeningBlock} 格挡。" +
        (SpeedBonus > 0 ? $"基础速度 +{SpeedBonus}。" : "") +
        (Protection > 0 ? $"每回合首次承受攻击生命伤害时，减免 {Protection} 点。" : "") +
        (Range != "Near" ? "每回合第一张远程攻击每段伤害 +1。" : "");

    internal string SourceSummary =>
        $"原作体力 {OriginalHp} · 混乱抗性 {OriginalPoise} · 速度 {SpeedMin}～{SpeedMax} · 初始速度骰 {SpeedDice} · 光芒 {Light}/{MaxLight}\n" +
        $"斩击／突刺／打击 · 体力 {Resists(BodyResists)} · 混乱 {Resists(PoiseResists)}";

    private static string Resists(IEnumerable<string> data) => string.Join("／", data.Select(resist => resist switch
    {
        "Fatal" or "Weak" => "×2", "Vulnerable" => "×1.5", "Endure" => "×0.5",
        "Resist" => "×0.25", "Immune" => "×0", _ => "×1",
    }));
}

internal sealed record KeyPassive(int Id, string Title, string SearchAlias, bool Transferable, int[] Sources,
    string Effect, KeyRule[] Rules);

internal enum KeyTrigger
{
    Opening, Turn, End, Play, Hit, Miss, Hurt, Kill, AllyDeath, Discard, Exhaust, ChargeSpend,
    Guarded, Emotion, StaggerClear, BuffGiven, Damage, Block, Reduce, Speed, GiveBleed, GiveBurn,
    GiveSmoke, Revive, MassScore, Trait,
}

internal enum KeyEffect
{
    Value, Heal, HealPct, Strength, Dexterity, Guard, Tempo, Draw, Energy, Block, Burn,
    BleedNext, Stagger, Weak, Fragile, Brittle, Paralyze, Damage, NextStrength, NextDexterity, NextGuard,
    NextEnergy, NextDraw, NextBlock, Spirit, CleanStagger, CleanOne, CleanBurn, Create, Ammo,
    LowStart, Discount, PickDie, RecoverCharge, Blade, Redirect, RandomBooster, Stance,
    Trigrams, Contract, Puppet, Restore, WoundStats, StaggerStats, BlockBreak, Breath, BurnMark, BurnSpread, Recycle,
    NextSpirit, ResolveHeat, RiskGuard, SmokeSkin, TrackHealing, SafetyNet, WoundedTempo, WoundedStrength,
    WoundedDexterity, AshGuard, Mirror, Dash, CleanOnStun, ChargeCap,
}

internal enum KeyWhen
{
    Any, Slash, Pierce, Blunt, Evade, FirstTurn, EarlyTurns, LaterTurn, FourthTurn, Ranged, RangedFirst, RangedFirstDie,
    Melee, FirstAttack, ThirdCard, ThirdAttackEarly, NewCard, DifferentThreeDice, FirstDie, SingleDie, HighCost, FoeBleed,
    FoeBurn, FoeSmoke, FoeParalyzed, FoeVulnerable, FoeDefends, BlockedFirst, Faster, FasterThree, SpeedFour,
    SpeedFive, LowFoe, LowHp, EmotionOne, EmotionTwo, EmotionThree, EmotionFour, EmotionFive,
    EmptyHand, FewCards, EmptyEnergy, NoPlay, Solo, TeamAlive, TeamDead, TookDamage, NoBlock, PreviousHurt,
    DiscardedLast, DidDiscard, ChargeLast, SpentLast, ChargeAny, ChargeSix, ChargeTen, SmokeSelf,
    SmokeEight, SmokeTen, BleedingSelf, BurningSelf, RecoveredStagger, AllyLost, AfterStun,
    Resonating, SmokeCard, LastTarget, Weakness, AmmoCard, RangedExhaust, Breakdown, BreakdownThree,
    BurningMelee, BleedingMelee, Unsealed, MarkedBurnCard,
}

internal enum KeyTarget { Self, Foe, RandomFoe, Enemies, Team, TwoFoes, TwoAllies, WeakestAlly, MostHurtAlly }

internal readonly record struct KeyRule(KeyTrigger Trigger, KeyEffect Effect, int Amount,
    KeyWhen When = KeyWhen.Any, KeyTarget Target = KeyTarget.Self,
    int Limit = 0, int Battle = 0, int Every = 1, int Chance = 100, bool PerTarget = false);

internal static partial class KeyPageCatalog
{
    internal static readonly string[] Chapters =
    ["图书馆默认", "都市传闻", "都市怪谈", "都市传说", "都市恶疾", "都市梦魇", "都市之星", "杂质", "原作不可获取"];

    private static class Index
    {
        internal static readonly Dictionary<int, KeyPage> PagesById = Pages.ToDictionary(page => page.Id);
        internal static readonly Dictionary<int, KeyPassive> PassivesById = Passives.ToDictionary(passive => passive.Id);
    }

    internal static KeyPage? FindPage(int id) => Index.PagesById.GetValueOrDefault(id);
    internal static KeyPassive? FindPassive(int id) => Index.PassivesById.GetValueOrDefault(id);

    internal static KeyPassive[] Equipped(KeyPage page, IEnumerable<int> transfers) => page.Innate
        .Concat(FilterTransfers(page, transfers)).Select(id => Index.PassivesById[id]).ToArray();

    internal static int[] FilterTransfers(KeyPage page, IEnumerable<int> ids) => ids.Distinct()
        .Where(id => !page.Innate.Contains(id) && FindPassive(id)?.Transferable == true).Order().ToArray();
}
