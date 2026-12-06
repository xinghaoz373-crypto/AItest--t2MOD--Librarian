using BaseLib.Abstracts;
using BaseLib.Utils;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;

namespace T2Mod.Cards;

/// <summary>
/// 食指示威的**基础牌**（4 张打击 + 4 张防御）。
///
/// ⚠️ 为什么要做成 8 个**不同的类型**而不是「4 张同名卡」：
/// 食指专属遗物「指令」的终结效果是「每场战斗首次使用 **6 张名称不同**的卡牌时获得剑刃解放」，
/// 而判重用的是卡牌的 <c>ModelId</c> —— 同名卡的 4 个副本只算 1 个。
/// 若沿用「4× 司书打击 + 4× 司书防御」，开局牌组只有 **4 个**不同名
/// （2 张基础 + 2 张招牌），前几场战斗根本凑不满 6 个，遗物等于没有终结效果。
/// 拆成 8 个不同名后，光开局牌组就有 **10 个**不同名，第一场战斗就能触发。
///
/// 数值与共享底牌完全一致（打击 6/升级+3，防御 5/升级+3），**只是名字不同** ——
/// 不引入任何强弱差异。
/// 稀有度保持 <c>Basic</c>：基础牌不该进奖励池（奖励侧按稀有度过滤掉 Basic）。
/// </summary>
public abstract class IndexBasicCard : ConstructedCardModel
{
    private readonly TargetType _target;
    private readonly int _damage;
    private readonly int _block;
    private readonly string _title;
    private readonly string _portrait;
    private readonly string _description;

    protected IndexBasicCard(int cost, CardType type, TargetType target,
                            int damage, int block, string title, string portrait)
        : base(cost, type, CardRarity.Basic, target, true, false)
    {
        WithTips(SlashHoverTip.For);
        _target = target;
        _damage = damage;
        _block = block;
        _title = title;
        _portrait = portrait;

        if (damage > 0)
            WithDamage(damage, 3);   // 升级 +3（增量，与 StrikeLibrarian 一致）
        if (block > 0)
            WithBlock(block, 3);     // 升级 +3（增量，与 DefendLibrarian 一致）

        _description = damage > 0 ? "#造成 !D! 点斩击伤害。获得 1 枚情感硬币。" : "#获得 !B! 点格挡和 1 枚情感硬币。";

        // ⛔ 类别标签**必须给**：原版会拿它反查「玩家的打击/防御牌」。
        // 例：原版遗物「巨大扭蛋」`LargeCapsule.AfterObtained` 里的
        //   character.CardPool.AllCards.First(c => c.Rarity == Basic && c.Tags.Contains(CardTag.Strike))
        // —— `First` 找不到就抛异常，异常被 Godot 的 Callable 边界吞掉（游戏不崩），
        //    于是 AfterObtained 后半截永不执行 = **能操作但流程走不下去**。见 DEVELOPMENT_LOG §33。
        // ⚠️ BaseLib 把 CanonicalTags **密封**了，只能用 WithTags——
        //    直接 override CanonicalTags 会编译不过（"继承成员是密封的"）。
        WithTags(damage > 0 ? CardTag.Strike : CardTag.Defend);
    }


    public override List<(string, string)> Localization => new CardLoc(
        Title: _title,
        Description: _description
    );

    /// <summary>卡面。骨架阶段复用已有 .ctex（必须给，理由见 StrikeLibrarian 的注释）。</summary>
    public override string CustomPortraitPath => _portrait;

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        if (_damage > 0)
        {
            await DamageCmd.Attack(DynamicVars.Damage.BaseValue)
                .FromCard(this, play)
                .Targeting(play.Target!)
                .Execute(ctx);
        }

        if (_block > 0)
        {
            await CreatureCmd.GainBlock(Owner.Creature, DynamicVars.Block, play, fast: false);
        }

        await PageCombat.GainEmotion(ctx, this);
    }
}

// ── 4 张打击（1 费，造成 6 点伤害） ──────────────────────────────
public sealed class IndexStrike1 : IndexBasicCard
{
    public IndexStrike1() : base(1, CardType.Attack, TargetType.AnyEnemy, 7, 0,
        "指令打击1", "res://mod/card_generic_attack.ctex") { }
}

public sealed class IndexStrike2 : IndexBasicCard
{
    public IndexStrike2() : base(1, CardType.Attack, TargetType.AnyEnemy, 7, 0,
        "指令打击2", "res://mod/card_generic_attack.ctex") { }
}

public sealed class IndexStrike3 : IndexBasicCard
{
    public IndexStrike3() : base(1, CardType.Attack, TargetType.AnyEnemy, 7, 0,
        "指令打击3", "res://mod/card_generic_attack.ctex") { }
}

public sealed class IndexStrike4 : IndexBasicCard
{
    public IndexStrike4() : base(1, CardType.Attack, TargetType.AnyEnemy, 7, 0,
        "指令打击4", "res://mod/card_generic_attack.ctex") { }
}

// ── 4 张防御（1 费，获得 5 点格挡） ─────────────────────────────
public sealed class IndexDefend1 : IndexBasicCard
{
    public IndexDefend1() : base(1, CardType.Skill, TargetType.Self, 0, 6,
        "指令防御1", "res://mod/card_generic_defend.ctex") { }
}

public sealed class IndexDefend2 : IndexBasicCard
{
    public IndexDefend2() : base(1, CardType.Skill, TargetType.Self, 0, 6,
        "指令防御2", "res://mod/card_generic_defend.ctex") { }
}

public sealed class IndexDefend3 : IndexBasicCard
{
    public IndexDefend3() : base(1, CardType.Skill, TargetType.Self, 0, 6,
        "指令防御3", "res://mod/card_generic_defend.ctex") { }
}

public sealed class IndexDefend4 : IndexBasicCard
{
    public IndexDefend4() : base(1, CardType.Skill, TargetType.Self, 0, 6,
        "指令防御4", "res://mod/card_generic_defend.ctex") { }
}
