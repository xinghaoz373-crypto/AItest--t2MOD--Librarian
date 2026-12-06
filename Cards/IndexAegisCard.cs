using BaseLib.Abstracts;
using BaseLib.Utils;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using T2Mod.Powers;

namespace T2Mod.Cards;

/// <summary>
/// 指令加护 —— 食指示威的初始牌（技能，1 费）。
///
/// 效果：**本回合中**，每命中一次「指令目标」，获得 4 点格挡（升级后 6）。
/// 实际生效的是 <see cref="DirectiveAegisPower"/>：本牌只是把它按当前的
/// <c>!B!</c> 数值挂到自己身上，剩下的交给能力在回合内监听命中。
///
/// 数值走 <c>WithBlock(4, 2)</c>（升级是**增量** +2 → 6），
/// 出牌时读 <c>DynamicVars.Block.IntValue</c> —— 它反映的是**升级后**的当前值
/// （`DynamicVar.IntValue => (int)BaseValue`，而 `UpgradeValueBy` 正是改 BaseValue）。
///
/// 稀有度取 <c>Common</c>：与另一张食指示威牌「剑刃解放-Ⅰ」一致，
/// 因此它**也在卡池里、也会出现在奖励中**（大混池的设计本就如此 ——
/// 所有流派的牌都在同一个池里，流派只影响倾向）。
/// </summary>
public sealed class IndexAegisCard : ConstructedCardModel
{
    public IndexAegisCard()
        : base(1, CardType.Skill, CardRarity.Common, TargetType.Self, true, false)
    {
        WithBlock(5, 2);
        WithVar("Guard", 3, 1);
    }

    public override List<(string, string)> Localization => new CardLoc(
        Title: "指令加护",
        Description: "#获得 {Guard} 层守护。本回合，每命中一次指令目标，获得 !B! 点格挡。"
    );

    /// <summary>卡面。骨架阶段复用已有 .ctex（必须给，理由见 StrikeLibrarian 的注释）。</summary>
    public override string CustomPortraitPath => "res://mod/aegis_card.ctex";

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await PowerCmd.Apply<GuardPower>(ctx, Owner.Creature, DynamicVars["Guard"].IntValue, Owner.Creature, this);
        await PageCombat.GainEmotion(ctx, this);
        await PowerCmd.Apply<DirectiveAegisPower>(
            ctx,
            Owner.Creature,
            DynamicVars.Block.IntValue,
            Owner.Creature,
            this,
            false
        );
    }
}
