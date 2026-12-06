using System.Runtime.CompilerServices;
using BaseLib.Abstracts;
using BaseLib.Utils;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.CardPools;

namespace T2Mod.Cards;

/// <summary>
/// 连续切割按本回合手牌中同时出现的同名牌数量减费。
/// </summary>
[Pool(typeof(ColorlessCardPool))]
public class ContinuousSlashCard : ConstructedCardModel
{
    /// <summary>
    /// 回合内棘轮计数器：以「战斗实例」为键，记录本回合中同名卡牌同时在手的最高数量。
    /// 回合号变化时清零（每回合重置）。用 ConditionalWeakTable 以战斗实例作弱键，战斗结束被 GC 后自动清除，不会内存泄漏。
    /// </summary>
    private static readonly ConditionalWeakTable<PlayerCombatState, TurnRatchet> MaxSeenPerTurn = new();

    public ContinuousSlashCard()
        : base(4, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy, true, false)
    {
        WithTips(SlashHoverTip.For);
        WithDamage(7, 1);
        WithBlock(6, 2);
        WithCostUpgradeBy(-1);
    }

    public override List<(string, string)> Localization => new CardLoc(
        Title: "连续切割",
        Description: "#造成 !D! 点伤害 3 次。\n获得 !B! 点格挡。\n手中每有一张同名卡牌，此牌费用减 1，本回合内只会降低、每回合重置。"
    );

    /// <summary>卡面（.pck 内的横版 .ctex，500×380，铺满游戏 250×190 卡面窗口）。遗物图标另用 continuous_slash.ctex。</summary>
    public override string CustomPortraitPath => "res://mod/continuous_slash_card.ctex";

    /// <summary>
    /// 动态费用（回合内棘轮）：手中每有一张同名卡牌，此牌费用减 1。
    /// 减费幅度 = 本回合同名牌同时在手的最高数量 - 1，回合内只降不升，每回合重置。
    /// </summary>
    public override bool TryModifyEnergyCostInCombat(CardModel card, decimal originalCost, out decimal modifiedCost)
    {
        modifiedCost = originalCost;
        if (card != this || originalCost <= 0m)
            return false;

        var combatState = Owner.PlayerCombatState;
        if (combatState == null)
            return false;

        int turn = combatState.TurnNumber;

        // 当前同名牌在手总数（含自身），并把本回合最高值往上棘轮
        int totalInHand = CountOtherCopiesInHand() + 1;
        var ratchet = MaxSeenPerTurn.GetValue(combatState, _ => new TurnRatchet());
        if (ratchet.Turn != turn)
        {
            // 进入新回合，棘轮清零
            ratchet.Turn = turn;
            ratchet.Max = 0;
        }
        ratchet.Max = Math.Max(ratchet.Max, totalInHand);

        // N 张同名 → 每张减 (N-1)
        int reduction = ratchet.Max - 1;
        if (reduction <= 0)
            return false;

        modifiedCost = Math.Max(0m, originalCost - reduction);
        return true;
    }

    private int CountOtherCopiesInHand()
    {
        var hand = Owner.PlayerCombatState?.Hand;
        if (hand == null)
            return 0;

        int count = 0;
        foreach (var card in hand.Cards)
        {
            if (card is ContinuousSlashCard && card != this)
                count++;
        }
        return count;
    }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await DamageCmd.Attack(DynamicVars.Damage.BaseValue)
            .FromCard(this, cardPlay)
            .Targeting(cardPlay.Target!)
            .WithHitCount(3)
            .Execute(choiceContext);

        await CreatureCmd.GainBlock(
            Owner.Creature,
            DynamicVars.Block,
            cardPlay,
            fast: false
        );
        await PageCombat.GainEmotion(choiceContext, this);
    }

    /// <summary>回合内棘轮计数器，只增不减；回合号变化时清零（每回合重置）。</summary>
    private sealed class TurnRatchet
    {
        public int Turn;   // 当前回合号（PlayerCombatState.TurnNumber）
        public int Max;    // 本回合内同名牌同时在手的最高数量

    }
}
