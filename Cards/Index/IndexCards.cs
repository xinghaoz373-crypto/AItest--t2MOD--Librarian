using BaseLib.Abstracts;
using BaseLib.Utils;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using T2Mod.Powers;

namespace T2Mod.Cards;

/// <summary>
/// 食指示威 17 张**手写卡**的共同基类。
///
/// 这些卡按用户手工表（`Desktop/司书-食指流派卡表.xlsx`）实现 —— 数值与效果都已脱离
/// 原始抓取数据，所以由生成器**排除**（见 `tools/gen_cards.py` 的 `SKIP_IDS`），改在这里手写。
///
/// ⛔ **类名沿用 `Page&lt;ID&gt;`**（如 `Page605008`）：ModelId 按类名计算
/// （`ModelDb.GetEntry(type) = Slugify(type.Name)`），改名会让进行中的存档里这些卡失效。
///
/// ⚠️ 这 17 张**必须显式列进 `LibrarianCardPool.GenerateAllCards()`**：
/// 它们出现在起始牌组里 → 会进 `ModelDb.AllCards` → Preload 会对每张卡读 `.Pool`，
/// 不在任何池里就抛异常并**打断整个 Preload**（DEVELOPMENT_LOG §20）。
/// </summary>
public abstract class IndexCard : ConstructedCardModel
{
    protected IndexCard(int cost, CardType type, CardRarity rarity, TargetType target)
        : base(cost, type, rarity, target, true, false)
    {
    }

    /// <summary>
    /// 把一张卡置入弃牌堆（可选直接给升级版）。
    ///
    /// ⚠️ 两个要点（照抄本项目 `CloneCopyCard` 的写法）：
    ///   1. 只能加**战斗**牌堆，且传入的卡**不能已有 Pile** —— 所以用 `CombatState.CreateCard` 现造；
    ///   2. **必须**用 `CardCmd.PreviewCardPileAdd` 包起来，否则弃牌堆数量角标不刷新
    ///      （`AddGeneratedCardToCombat` 本身只发 `CardAdded`/`ContentsChanged`）。
    /// </summary>
    protected async Task AddCardToDiscard<T>(bool upgraded = false) where T : CardModel
    {
        var combatState = CombatState;
        if (combatState == null)
            return;

        var card = combatState.CreateCard<T>(Owner);
        if (card == null)
            return;

        if (upgraded)
            CardCmd.Upgrade(card);

        CardCmd.PreviewCardPileAdd(
            await CardPileCmd.AddGeneratedCardToCombat(card, PileType.Discard, Owner));
    }

    /// <summary>打出一段伤害（可指定段数）。</summary>
    protected async Task AttackAsync(PlayerChoiceContext ctx, CardPlay play, decimal perHit, int hits)
    {
        await DamageCmd.Attack(perHit)
            .FromCard(this, play)
            .Targeting(play.Target!)
            .WithHitCount(hits)
            .Execute(ctx);
    }

    /// <summary>打出全体伤害（一段）。</summary>
    protected async Task AttackAllAsync(PlayerChoiceContext ctx, CardPlay play, decimal perHit)
    {
        await DamageCmd.Attack(perHit)
            .FromCard(this, play)
            .TargetingAllOpponents(CombatState!)
            .Execute(ctx);
    }

    /// <summary>「独一」加成的每段额外伤害（无加成时返回 0）。只应在 <c>OnPlay</c> 里调用。</summary>
    protected decimal UniqueBonus(string varName)
    {
        return IndexState.IsUnique(Owner) ? DynamicVars[varName].BaseValue : 0m;
    }

    /// <summary>
    /// 「仅自身处于剑刃解放时可用」的判定。
    ///
    /// ⚠️ **必须防御性取值**：`IsPlayable` 会被 UI 在**任意时刻**读取 ——
    /// 包括**卡牌图鉴 / 卡牌库**，那时手里的是**规范实例**（非 mutable），
    /// 而 `CardModel.Owner` 内部有 `AssertMutable()`，直接取会**抛异常**。
    /// （同一类坑在遗物的 `DisplayAmount` 上已经踩过一次。）
    /// 所以：非可变实例一律返回 <c>true</c>（图鉴里正常显示），再兜一层 try/catch。
    /// </summary>
    protected bool BladeLiberationReady
    {
        get
        {
            try
            {
                if (!IsMutable)
                    return true;
                return IndexState.HasBladeLiberation(Owner);
            }
            catch
            {
                return true;
            }
        }
    }
}

// ════════════════════════════════════════════════════════════════════
// 剑刃解放系列（Ⅰ → Ⅱ → Ⅲ，逐级置入弃牌堆）
// ════════════════════════════════════════════════════════════════════

/// <summary>剑刃解放-Ⅰ（原页 605008）—— 0 费，造成 5(7) 伤害。消耗，将「剑刃解放-Ⅱ+」置入弃牌堆。</summary>
public sealed class Page605008 : IndexCard
{
    public Page605008() : base(0, CardType.Attack, CardRarity.Common, TargetType.AnyEnemy)
    {
        WithDamage(5, 2);
        WithKeyword(CardKeyword.Exhaust);
    }

    public override List<(string, string)> Localization => new CardLoc(
        Title: "剑刃解放-Ⅰ",
        Description: "#造成 !D! 点伤害。\n将 1 张 *剑刃解放-Ⅱ*（已升级）置入弃牌堆。"
    );

    public override string CustomPortraitPath => "res://mod/continuous_slash_card.ctex";

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await AttackAsync(ctx, play, DynamicVars.Damage.BaseValue, 1);
        await AddCardToDiscard<Page605009>(upgraded: true);
    }
}

/// <summary>剑刃解放-Ⅱ（原页 605009）—— 0 费，造成 3(5) 伤害 2 次。消耗，将「剑刃解放-Ⅲ+」置入弃牌堆。</summary>
public sealed class Page605009 : IndexCard
{
    public Page605009() : base(0, CardType.Attack, CardRarity.Token, TargetType.AnyEnemy)
    {
        WithDamage(3, 2);
        WithKeyword(CardKeyword.Exhaust);
    }

    public override List<(string, string)> Localization => new CardLoc(
        Title: "剑刃解放-Ⅱ",
        Description: "#造成 !D! 点伤害 2 次。\n将 1 张 *剑刃解放-Ⅲ*（已升级）置入弃牌堆。"
    );

    public override string CustomPortraitPath => "res://mod/continuous_slash_card.ctex";

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await AttackAsync(ctx, play, DynamicVars.Damage.BaseValue, 2);
        await AddCardToDiscard<Page605010>(upgraded: true);
    }
}

/// <summary>剑刃解放-Ⅲ（原页 605010）—— 0 费，造成 4(6) 伤害 2 次；抽 1 张牌并回复 1 点能量。</summary>
public sealed class Page605010 : IndexCard
{
    public Page605010() : base(0, CardType.Attack, CardRarity.Token, TargetType.AnyEnemy)
    {
        WithDamage(4, 2);
    }

    public override List<(string, string)> Localization => new CardLoc(
        Title: "剑刃解放-Ⅲ",
        Description: "#造成 !D! 点伤害 2 次。\n抽 1 张牌，回复 1 点能量。"
    );

    public override string CustomPortraitPath => "res://mod/continuous_slash_card.ctex";

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await AttackAsync(ctx, play, DynamicVars.Damage.BaseValue, 2);
        await CardPileCmd.Draw(ctx, 1, Owner);
        await PlayerCmd.GainEnergy(1, Owner);
    }
}

// ════════════════════════════════════════════════════════════════════
// 普通 / 罕见
// ════════════════════════════════════════════════════════════════════

/// <summary>乱剑劈砍（原页 605007）—— 1 费，造成 4(5) 伤害 2 次；抽 {Draw} 张；独一则回复 1 能量。</summary>
public sealed class Page605007 : IndexCard
{
    public Page605007() : base(1, CardType.Attack, CardRarity.Common, TargetType.AnyEnemy)
    {
        WithDamage(4, 1);
        WithVar("Draw", 1, 1);
    }

    public override List<(string, string)> Localization => new CardLoc(
        Title: "乱剑劈砍",
        Description: "#造成 !D! 点伤害 2 次。\n抽 {Draw} 张牌。\n若处于独一状态，回复 1 点能量。"
    );

    public override string CustomPortraitPath => "res://mod/ominous_force_card.ctex";

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await AttackAsync(ctx, play, DynamicVars.Damage.BaseValue, 2);
        await CardPileCmd.Draw(ctx, DynamicVars["Draw"].IntValue, Owner);

        if (IndexState.IsUnique(Owner))
            await PlayerCmd.GainEnergy(1, Owner);
    }
}

/// <summary>搜捕目标（原页 505006）—— 1 费，造成 6(8) 伤害、获得 6(8) 格挡；施加 1(2) 束缚；
/// 手牌数不低于 {Threshold} 时额外造成 1 次伤害。</summary>
public sealed class Page505006 : IndexCard
{
    public Page505006() : base(1, CardType.Attack, CardRarity.Rare, TargetType.AnyEnemy)
    {
        WithDamage(6, 2);
        WithBlock(6, 2);
        WithVar("Bind", 1, 1);
        WithVar("Threshold", 7, -2);   // 升级让门槛**降低**（更容易触发）
    }

    public override List<(string, string)> Localization => new CardLoc(
        Title: "搜捕目标",
        Description: "#造成 !D! 点伤害，获得 !B! 点格挡。\n施加 {Bind} 层束缚。\n手牌数不低于 {Threshold} 时，额外造成 1 次伤害。"
    );

    public override string CustomPortraitPath => "res://mod/calm_mind_card.ctex";

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        var hits = IndexState.HandCount(Owner) >= DynamicVars["Threshold"].IntValue ? 2 : 1;
        await AttackAsync(ctx, play, DynamicVars.Damage.BaseValue, hits);
        await CreatureCmd.GainBlock(Owner.Creature, DynamicVars.Block, play, fast: false);

        if (play.Target != null)
            await PowerCmd.Apply<IndexBindPower>(ctx, play.Target, DynamicVars["Bind"].IntValue, Owner.Creature, this, false);
    }
}

/// <summary>狂热信仰（原页 505005）—— 1 费，造成 4(5) 伤害 2 次；回复 1 点能量。</summary>
public sealed class Page505005 : IndexCard
{
    public Page505005() : base(1, CardType.Attack, CardRarity.Common, TargetType.AnyEnemy)
    {
        WithDamage(4, 1);
    }

    public override List<(string, string)> Localization => new CardLoc(
        Title: "狂热信仰",
        Description: "#造成 !D! 点伤害 2 次。\n回复 1 点能量。"
    );

    public override string CustomPortraitPath => "res://mod/calm_mind_card.ctex";

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await AttackAsync(ctx, play, DynamicVars.Damage.BaseValue, 2);
        await PlayerCmd.GainEnergy(1, Owner);
    }
}

/// <summary>苦行之刃（原页 505007）—— 1 费，造成 12 伤害 2 次；使用时自身本回合失去 {Loss} 力量。</summary>
public sealed class Page505007 : IndexCard
{
    public Page505007() : base(1, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy)
    {
        WithDamage(12, 0);          // 升级不增伤害，只减轻代价
        WithVar("Loss", 4, -2);     // 4 → 2
    }

    public override List<(string, string)> Localization => new CardLoc(
        Title: "苦行之刃",
        Description: "#造成 !D! 点伤害 2 次。\n使用时自身本回合失去 {Loss} 点力量。"
    );

    public override string CustomPortraitPath => "res://mod/ominous_force_card.ctex";

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        // 代价先生效（本回合力量下降），再结算伤害
        await PowerCmd.Apply<IndexStrengthLossPower>(ctx, Owner.Creature, DynamicVars["Loss"].IntValue, null, this, false);
        await AttackAsync(ctx, play, DynamicVars.Damage.BaseValue, 2);
    }
}

/// <summary>严穆代行（原页 605004）—— 2 费，造成 6(7) 伤害 2 次、获得 7(8) 格挡；独一则获得 {Vigor} 点活力。</summary>
public sealed class Page605004 : IndexCard
{
    public Page605004() : base(2, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy)
    {
        WithDamage(6, 1);
        WithBlock(7, 1);
        WithVar("Vigor", 5, 3);
    }

    public override List<(string, string)> Localization => new CardLoc(
        Title: "严穆代行",
        Description: "#造成 !D! 点伤害 2 次，获得 !B! 点格挡。\n若处于独一状态，获得 {Vigor} 点活力。"
    );

    public override string CustomPortraitPath => "res://mod/clone_copy_card.ctex";

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await AttackAsync(ctx, play, DynamicVars.Damage.BaseValue, 2);
        await CreatureCmd.GainBlock(Owner.Creature, DynamicVars.Block, play, fast: false);

        if (IndexState.IsUnique(Owner))
            await PowerCmd.Apply<VigorPower>(ctx, Owner.Creature, DynamicVars["Vigor"].IntValue, Owner.Creature, this, false);
    }
}

/// <summary>执行指令（原页 505002）—— 2 费，造成 3(4) 伤害 3 次；独一则每段额外造成 {Bonus} 点伤害。</summary>
public sealed class Page505002 : IndexCard
{
    public Page505002() : base(2, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy)
    {
        WithDamage(3, 1);
        WithVar("Bonus", 2, 2);
    }

    public override List<(string, string)> Localization => new CardLoc(
        Title: "执行指令",
        Description: "#造成 !D! 点伤害 3 次。\n若处于独一状态，每段额外造成 {Bonus} 点伤害。"
    );

    public override string CustomPortraitPath => "res://mod/ominous_force_card.ctex";

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await AttackAsync(ctx, play, DynamicVars.Damage.BaseValue + UniqueBonus("Bonus"), 3);
    }
}

/// <summary>指令所向（原页 505001）—— 2 费，造成 5(6) 伤害 2 次；本回合施加 2 层易损；独一则额外 1 次伤害。</summary>
public sealed class Page505001 : IndexCard
{
    public Page505001() : base(2, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy)
    {
        WithDamage(5, 1);
    }

    public override List<(string, string)> Localization => new CardLoc(
        Title: "指令所向",
        Description: "#造成 !D! 点伤害 2 次。\n本回合施加 2 层易损。\n若处于独一状态，额外造成 1 次伤害。"
    );

    public override string CustomPortraitPath => "res://mod/calm_mind_card.ctex";

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        // 易损先生效，本次伤害就能吃到加成
        if (play.Target != null)
            await PowerCmd.Apply<IndexFragilePower>(ctx, play.Target, 2, Owner.Creature, this, false);

        var hits = IndexState.IsUnique(Owner) ? 3 : 2;
        await AttackAsync(ctx, play, DynamicVars.Damage.BaseValue, hits);
    }
}

/// <summary>残酷刑罚（原页 505003）—— 2 费，造成 6(7) 伤害 2 次；独一则每段额外造成 {Bonus} 点伤害。</summary>
public sealed class Page505003 : IndexCard
{
    public Page505003() : base(2, CardType.Attack, CardRarity.Rare, TargetType.AnyEnemy)
    {
        WithDamage(6, 1);
        WithVar("Bonus", 5, 3);
    }

    public override List<(string, string)> Localization => new CardLoc(
        Title: "残酷刑罚",
        Description: "#造成 !D! 点伤害 2 次。\n若处于独一状态，每段额外造成 {Bonus} 点伤害。"
    );

    public override string CustomPortraitPath => "res://mod/continuous_slash_card.ctex";

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await AttackAsync(ctx, play, DynamicVars.Damage.BaseValue + UniqueBonus("Bonus"), 2);
    }
}

/// <summary>铁索捆缚（原页 605006）—— 2 费，造成 6(8) 伤害 2 次；命中使敌方本回合失去 {Loss} 力量；独一则每段额外 {Bonus}。</summary>
public sealed class Page605006 : IndexCard
{
    public Page605006() : base(2, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy)
    {
        WithDamage(6, 2);
        WithVar("Loss", 2, 2);
        WithVar("Bonus", 2, 2);
    }

    public override List<(string, string)> Localization => new CardLoc(
        Title: "铁索捆缚",
        Description: "#造成 !D! 点伤害 2 次。\n命中使敌方本回合失去 {Loss} 点力量。\n若处于独一状态，每段额外造成 {Bonus} 点伤害。"
    );

    public override string CustomPortraitPath => "res://mod/clone_copy_card.ctex";

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await AttackAsync(ctx, play, DynamicVars.Damage.BaseValue + UniqueBonus("Bonus"), 2);

        if (play.Target != null)
            await PowerCmd.Apply<IndexStrengthLossPower>(ctx, play.Target, DynamicVars["Loss"].IntValue, null, this, false);
    }
}

// ════════════════════════════════════════════════════════════════════
// 稀有（其中三张需要「剑刃解放」才能打出）
// ════════════════════════════════════════════════════════════════════

/// <summary>一剑斩首（原页 605003）—— 3 费，造成 19(25) 伤害。
/// 仅「剑刃解放」时可用；目标为指令目标时伤害翻倍；命中使敌方失去等值的本回合力量。</summary>
public sealed class Page605003 : IndexCard
{
    public Page605003() : base(3, CardType.Attack, CardRarity.Rare, TargetType.AnyEnemy)
    {
        WithDamage(19, 6);
    }

    /// <summary>「仅自身处于剑刃解放时可用」—— 卡面会在不满足时变灰。</summary>
    protected override bool IsPlayable => BladeLiberationReady;

    public override List<(string, string)> Localization => new CardLoc(
        Title: "一剑斩首",
        Description: "#仅自身处于剑刃解放时可用。\n造成 !D! 点伤害。\n若目标为指令目标，伤害翻倍；命中使敌方失去等值的本回合力量。"
    );

    public override string CustomPortraitPath => "res://mod/ominous_force_card.ctex";

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        var target = play.Target;
        var perHit = DynamicVars.Damage.BaseValue;
        if (IndexState.IsDirectiveTarget(target))
            perHit *= 2m;

        await AttackAsync(ctx, play, perHit, 1);

        if (target != null)
            await PowerCmd.Apply<IndexStrengthLossPower>(ctx, target, (int)perHit, null, this, false);
    }
}

/// <summary>全数歼灭（原页 605005）—— 2 费，造成 7(9) 伤害 2 次；目标血量低于 50% 时伤害提高一半；击杀则自身获得 {Gain} 力量。</summary>
public sealed class Page605005 : IndexCard
{
    public Page605005() : base(2, CardType.Attack, CardRarity.Rare, TargetType.AnyEnemy)
    {
        WithDamage(7, 2);
        WithVar("Gain", 3, 2);
    }

    public override List<(string, string)> Localization => new CardLoc(
        Title: "全数歼灭",
        Description: "#造成 !D! 点伤害 2 次。\n目标生命低于一半时，伤害提高一半。\n若击杀目标，自身获得 {Gain} 点力量。"
    );

    public override string CustomPortraitPath => "res://mod/continuous_slash_card.ctex";

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        var target = play.Target;
        var perHit = DynamicVars.Damage.BaseValue;

        if (target != null && target.MaxHp > 0 && target.CurrentHp * 2 < target.MaxHp)
            perHit = perHit * 3m / 2m;   // 提高一半（向下取整）

        await AttackAsync(ctx, play, perHit, 2);

        if (target != null && !target.IsAlive)
            await PowerCmd.Apply<StrengthPower>(ctx, Owner.Creature, DynamicVars["Gain"].IntValue, Owner.Creature, this, false);
    }
}

/// <summary>指令之意（原页 505004）—— 3 费，造成 6(8) 伤害 3 次、获得 6(8) 格挡；独一则抽 {Draw} 张牌。</summary>
public sealed class Page505004 : IndexCard
{
    public Page505004() : base(3, CardType.Attack, CardRarity.Common, TargetType.AnyEnemy)
    {
        WithDamage(6, 2);
        WithBlock(6, 2);
        WithVar("Draw", 3, 1);
    }

    public override List<(string, string)> Localization => new CardLoc(
        Title: "指令之意",
        Description: "#造成 !D! 点伤害 3 次，获得 !B! 点格挡。\n若处于独一状态，抽 {Draw} 张牌。"
    );

    public override string CustomPortraitPath => "res://mod/calm_mind_card.ctex";

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await AttackAsync(ctx, play, DynamicVars.Damage.BaseValue, 3);
        await CreatureCmd.GainBlock(Owner.Creature, DynamicVars.Block, play, fast: false);

        if (IndexState.IsUnique(Owner))
            await CardPileCmd.Draw(ctx, DynamicVars["Draw"].IntValue, Owner);
    }
}

/// <summary>斩尽杀绝（原页 605001）—— 3 费，对**所有敌人**造成 17(22) 伤害。
/// 仅「剑刃解放」时可用；命中使各敌方失去等值的本回合力量。</summary>
public sealed class Page605001 : IndexCard
{
    public Page605001() : base(3, CardType.Attack, CardRarity.Rare, TargetType.AllEnemies)
    {
        WithDamage(17, 5);
    }

    protected override bool IsPlayable => BladeLiberationReady;

    public override List<(string, string)> Localization => new CardLoc(
        Title: "斩尽杀绝",
        Description: "#仅自身处于剑刃解放时可用。\n对所有敌人造成 !D! 点伤害，\n并使它们失去等值的本回合力量。"
    );

    public override string CustomPortraitPath => "res://mod/ominous_force_card.ctex";

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        var perHit = DynamicVars.Damage.BaseValue;
        await AttackAllAsync(ctx, play, perHit);

        var enemies = CombatState?.HittableEnemies;
        if (enemies == null)
            return;

        foreach (var enemy in enemies)
            await PowerCmd.Apply<IndexStrengthLossPower>(ctx, enemy, (int)perHit, null, this, false);
    }
}

/// <summary>激流送葬（原页 605002）—— 3 费，造成 1 伤害 {Hits} 次；**每次命中追加 7 点伤害**；使**敌方**失去 2 临时力量。
/// 仅「剑刃解放」时可用。</summary>
public sealed class Page605002 : IndexCard
{
    /// <summary>每次命中额外追加的伤害（用户表的写法：「每次命中追加7点伤害」）。</summary>
    private const int ExtraPerHit = 7;

    public Page605002() : base(3, CardType.Attack, CardRarity.Rare, TargetType.AnyEnemy)
    {
        WithDamage(1, 0);
        WithVar("Hits", 7, 3);          // 7 → 10 段（升级加段数，不加每段伤害）
        WithVar("Loss", 2, 0);
    }

    protected override bool IsPlayable => BladeLiberationReady;

    public override List<(string, string)> Localization => new CardLoc(
        Title: "激流送葬",
        Description: "#仅自身处于剑刃解放时可用。\n造成 !D! 点伤害 {Hits} 次，每次命中追加 7 点伤害。\n使敌方失去 {Loss} 点临时力量。"
    );

    public override string CustomPortraitPath => "res://mod/continuous_slash_card.ctex";

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await AttackAsync(ctx, play, DynamicVars.Damage.BaseValue + ExtraPerHit, DynamicVars["Hits"].IntValue);

        // ⚠️ 力量削减是扣**敌方**的 —— 全部 17 张里只有「苦行之刃」是扣自己（用户确认）
        if (play.Target != null)
            await PowerCmd.Apply<IndexStrengthLossPower>(ctx, play.Target, DynamicVars["Loss"].IntValue, null, this, false);
    }
}
