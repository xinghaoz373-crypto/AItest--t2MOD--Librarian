using System.Linq;
using BaseLib.Abstracts;
using BaseLib.Utils;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.CardPools;

namespace T2Mod.Cards;

/// <summary>
/// 克隆复制 — 1费 无色攻击牌
/// 造成 4 点伤害，获得 3 点格挡。
/// 将手牌中费用最高的牌的复制品加入弃牌堆。消耗。
/// 升级：费用 1→0。
/// </summary>
[Pool(typeof(ColorlessCardPool))]
public class CloneCopyCard : ConstructedCardModel
{
    public CloneCopyCard()
        : base(1, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy, true, false)
    {
        WithDamage(4, 0);                   // 基础 4 点伤害，升级不变
        WithBlock(3, 0);                    // 基础 3 点格挡，升级不变
        WithCostUpgradeBy(-1);              // 升级后费用 -1 (1 → 0)
        WithKeyword(CardKeyword.Exhaust);   // 消耗
    }

    public override List<(string, string)> Localization => new CardLoc(
        Title: "克隆复制",
        Description: "#造成 !D! 点伤害。\n获得 !B! 点格挡。\n将手牌中费用最高的牌的复制品加入弃牌堆。"
    );

    /// <summary>卡面（横版 .ctex）。</summary>
    public override string CustomPortraitPath => "res://mod/clone_copy_card.ctex";

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        // 1. 造成 4 点伤害
        await DamageCmd.Attack(DynamicVars.Damage.BaseValue)
            .FromCard(this, cardPlay)
            .Targeting(cardPlay.Target!)
            .Execute(choiceContext);

        // 2. 获得 3 点格挡
        await CreatureCmd.GainBlock(Owner.Creature, DynamicVars.Block, cardPlay, fast: false);

        // 3. 找到手牌中费用最高的牌（排除自身），复制一份加入弃牌堆
        var hand = Owner.PlayerCombatState?.Hand;
        if (hand == null)
            return;

        var highestCostCard = hand.Cards
            .Where(c => c != this)
            .OrderByDescending(c => c.EnergyCost.GetWithModifiers(CostModifiers.All))
            .FirstOrDefault();

        if (highestCostCard != null)
        {
            var clone = highestCostCard.CreateClone();
            // PreviewCardPileAdd 会触发卡牌飞入动画，动画完成时调用 InvokeCardAddFinished，
            // 这是弃牌堆数量角标刷新的唯一来源（AddGeneratedCardToCombat 本身只发 CardAdded/ContentsChanged）。
            CardCmd.PreviewCardPileAdd(await CardPileCmd.AddGeneratedCardToCombat(clone, PileType.Discard, Owner));
        }
    }
}
