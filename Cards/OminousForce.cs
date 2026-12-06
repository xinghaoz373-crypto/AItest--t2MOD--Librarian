using BaseLib.Abstracts;
using BaseLib.Utils;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models.CardPools;
using T2Mod.Powers;

namespace T2Mod.Cards;

/// <summary>
/// 不祥之力 — 0费 无色技能牌
/// 获得 3 点能量，下回合失去 3 点能量。
/// 升级后获得 4 点能量和保留。
/// </summary>
[Pool(typeof(ColorlessCardPool))]
public class OminousForceCard : ConstructedCardModel
{
    public OminousForceCard()
        : base(0, CardType.Skill, CardRarity.Uncommon, TargetType.Self, true, false)
    {
        WithEnergy(3, 1);
        WithKeyword(CardKeyword.Retain, UpgradeType.Add);
    }

    public override List<(string, string)> Localization => new CardLoc(
        Title: "不祥之力",
        Description: "#获得 !E! 点能量。\n下回合失去 3 点能量。"
    );

    /// <summary>卡面（横版 .ctex）。</summary>
    public override string CustomPortraitPath => "res://mod/ominous_force_card.ctex";

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await PlayerCmd.GainEnergy(DynamicVars.Energy.IntValue, Owner);
        await PowerCmd.Apply<PageEnergyDebtPower>(ctx, Owner.Creature, 3, Owner.Creature, this);
        await PageCombat.GainEmotion(ctx, this);
    }
}
