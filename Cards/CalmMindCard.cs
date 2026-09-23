using System.Linq;
using BaseLib.Abstracts;
using BaseLib.Utils;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.CardPools;
using MegaCrit.Sts2.Core.Models.Powers;

namespace T2Mod.Cards;

/// <summary>
/// 平心静气 — 0费 攻击牌
/// 造成 5(→7) 点伤害，选择丢弃一张牌，下回合抽 2 张牌。
/// </summary>
[Pool(typeof(ColorlessCardPool))]
public class CalmMindCard : ConstructedCardModel
{
    public CalmMindCard()
        : base(0, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy, false, false)
    {
        WithDamage(5, 2);       // 基础 5 点伤害，升级 +2 = 7
    }

    public override List<(string, string)> Localization => new CardLoc(
        Title: "平心静气",
        Description: "#造成 !D! 点伤害。\n选择丢弃一张牌。\n下回合抽 2 张牌。"
    );

    /// <summary>卡面（横版 .ctex）。</summary>
    public override string CustomPortraitPath => "res://mod/calm_mind_card.ctex";

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        // 1. 造成伤害
        await DamageCmd.Attack(DynamicVars.Damage.BaseValue)
            .FromCard(this, cardPlay)
            .Targeting(cardPlay.Target!)
            .Execute(choiceContext);

        if (Owner is not Player player)
            return;

        // 2. 从手牌选择 1 张丢弃（返回 IEnumerable，取第一张）
        var card = (await CardSelectCmd.FromHandForDiscard(
            choiceContext,
            player,
            new CardSelectorPrefs(CardSelectorPrefs.DiscardSelectionPrompt, 1),
            null,
            this
        )).FirstOrDefault();

        if (card != null)
        {
            await CardCmd.Discard(choiceContext, card);
        }

        // 3. 下回合抽 2 张
        await PowerCmd.Apply<DrawCardsNextTurnPower>(
            choiceContext, Owner.Creature,
            2,
            Owner.Creature, this, false
        );
    }
}
