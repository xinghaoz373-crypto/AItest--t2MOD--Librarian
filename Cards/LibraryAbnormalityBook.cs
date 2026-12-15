using BaseLib.Abstracts;
using BaseLib.Utils;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using T2Mod.Powers;

namespace T2Mod.Cards;

public enum BookMoment
{
    Apply, Start, EnemyStart, End, BeforeAttack, Play, Attack, Hit, Miss, Hurt, AllyHurt,
    Blocked, BlockParty, AfterHits, Guarded, CounterConnected, Kill, Death,
    AllyDeath, Staggered, Victory, Offense, Defense, ClashScore, CounterPower, DamageMod,
    DamageScale, HurtMod, HurtScale, BlockMod, BlockScale, Cost, Setback,
}

public enum BookEffect
{
    Aroma, Atonement, AttackEdge, Awaken, Baptism, BattleMaxHp, Betray, Bind, Bleed, Block,
    Brittle, Burn, BurnEdge, Charm, Clean, Cocoon, CopyIntent, Corpse, CorpseStrength, Corrosion,
    CorrosionBind, CounterThorn, Courage, Create, Damage, Defenders, Delta, Despair, Devour,
    DevourEnergy, DevourGuard, Dexterity, Die, DiscountHigh, DiscountPair, Draw, EndTurn, Energy,
    Evade, Expression, FairyBite, FairyCare, Fatal, Filth, Focus, FocusRoll, FollowRoute,
    Fragile, Friend, FriendReward, Frost, Gifts, Gold, Greedy, GreedyRisk, Guard, GuardRetort,
    Hammer, Harvest, Heal, HealPercent, Hug, HuntAllies, Immortal, Intruder, Lantern, LastFlame,
    LifeSteal, Malice, Mark, Matches, MatchPower, MaxDamage, MaxEnergy, Memory, MemoryDiscount,
    Nail, Nettle, Nihil, Pain, Paralyze, PebbleReward, Pebbles, Permanent, Petal, Plant, Pleasure,
    Prank, Present, RandomCost, RecoverStagger, Reflection, Reprise, ReshuffleHand, Retort, Rhythm,
    Route, Scale, Seal, SelfPercent, SpeedDelta, Spring, Stagger, StaggerEdge, StaggerPercent,
    StatusImmunity, Steady, Streak, Strength, Stun, Tear, Tempo, Threat, TimberHeart, Umbrella, UnhurtGain,
    UnhurtReset, Watching, Weak, Wisdom, WolfClaw, WoundRally, Wrath,
    AlternateNail, ClawEdge, Frail, Vulnerable,
}

public enum BookTarget { Self, Foe, Foes, RandomFoe, Team, WeakAlly, Others }

public enum BookCondition
{
    Always, AttackOrSkill, Awakened, BaptismCard, BirdComplete, Bleeding, Blunt, Bound, Burning,
    EnemyAttacks, EnemyDebuffed, EnemyHalf, EnemyIdle, EnemyInjured, EnemyLow, Energy, Evade,
    FirstLast, Focus, FocusedPierce, FullEnergy, Guard, HasBaptism, HasDebuff, LastDie, Lowest,
    LowHp, OutcomeAtLeast, NihilComplete, NoHit, NoHurt, Pierce, PlainBlock, Powered, RicherFoe, Route,
    SameTarget, Single, SingleBleeding, SingleBlunt, SingleHighest, SinglePierce, SingleSlash,
    SingleStaggered, Slash, Slower, Solo, TeamBooks, Unfused, WhiteNight,
    Ordinary, Heavy, OrdinarySlash, OrdinaryPressure, OrdinaryIncoming, OrdinaryAoe,
    Evasive, NativeHurt, NeedsMeal, NeedsMemory, SkillBlock, OpenHand, SameFoe, AwakenedHit,
}

public readonly record struct BookRule(BookMoment Moment, BookEffect Effect, int Amount,
    BookTarget Target = BookTarget.Self, BookCondition Condition = BookCondition.Always,
    int Threshold = 0, int Every = 1, int Limit = 0, int Chance = 100, int Delay = 0);

public abstract class LibraryAbnormalityBook : AbnormalityBook
{
    private readonly string _title;
    private readonly string _description;
    private readonly string _art;

    protected LibraryAbnormalityBook(string key, string title, int cost, string art, string floor,
        string polarity, int tier, string description, Type badgeType, BookRule[] rules) : base(cost)
    {
        Key = key;
        IsBreakdown = polarity == "崩坏";
        _title = title;
        _art = $"res://mod/{art}.ctex";
        _description = $"#{description}\n{floor} · {polarity} {tier}";
        BadgeType = badgeType;
        Rules = rules;
        if (cost > 0)
            WithCostUpgradeBy(-1);
        else
            WithKeyword(CardKeyword.Innate, UpgradeType.Add);
    }

    internal string Key { get; }
    internal bool IsBreakdown { get; }
    internal Type BadgeType { get; }
    internal IReadOnlyList<BookRule> Rules { get; }
    public override string CustomPortraitPath => _art;
    public override List<(string, string)> Localization => new CardLoc(_title, _description);

    internal override Task Activate(PlayerChoiceContext ctx) => LibraryBookPower.Open(ctx, this);
}
