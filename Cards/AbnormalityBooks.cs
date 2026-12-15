using BaseLib.Abstracts;
using BaseLib.Utils;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.CardPools;
using T2Mod.Powers;

namespace T2Mod.Cards;

public abstract class AbnormalityBook : ConstructedCardModel
{
    protected AbnormalityBook(int cost = 1) : base(cost, CardType.Power, CardRarity.Rare, TargetType.Self, true, false)
    {
    }

    // 独立运行时仅给战斗内生成的模型提供牌框归属，绝不向公共池或角色池注入书页。
    public override CardPoolModel Pool => PageRuntime.HasLibrarian ? base.Pool : ModelDb.CardPool<TokenCardPool>();
    public override CardPoolModel VisualCardPool => ModelDb.CardPool<ColorlessCardPool>();

    // 司书牌组中的能力牌仍按正常出牌结算。情感选页仅展开能力，不伪造出牌、消耗能量或再赚硬币。
    internal abstract Task Activate(PlayerChoiceContext ctx);
    protected sealed override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await Activate(ctx);
        await PageCombat.GainEmotion(ctx, this);
    }
}

public sealed class JudgementBook : AbnormalityBook
{
    internal const string PortraitAsset = "res://mod/abno_judgement_card.ctex";

    public JudgementBook()
    {
        WithVar("Sin", 1, 1);
        WithTip(typeof(AbnormalitySinPower));
    }

    public override List<(string, string)> Localization => new CardLoc(
        "审判", "#本场战斗中，你的攻击牌每段打穿敌人的格挡时，对其施加 {Sin} 层罪孽。目标回合开始时若有至少 5 层，清空并造成其最大生命 20% 的无视格挡伤害，至少 12 点。");

    public override string CustomPortraitPath => PortraitAsset;

    internal override async Task Activate(PlayerChoiceContext ctx)
    {
        await PowerCmd.Apply<JudgementBookPower>(ctx, Owner.Creature, DynamicVars["Sin"].IntValue,
            Owner.Creature, this);
    }
}

public sealed class BloodObsessionBook : AbnormalityBook
{
    internal const string PortraitAsset = "res://mod/abno_obsession_card.ctex";

    public BloodObsessionBook()
    {
        WithVar("Bleed", 1, 1);
        WithTip(typeof(BleedPower));
    }

    public override List<(string, string)> Localization => new CardLoc(
        "血之渴望", "#本场战斗中，你的攻击牌每段打穿敌人的格挡时，对其施加 {Bleed} 层流血。你对敌人施加的流血和你受到的流血都翻倍，包含本页施加的流血。");

    public override string CustomPortraitPath => PortraitAsset;

    internal override async Task Activate(PlayerChoiceContext ctx)
    {
        await PowerCmd.Apply<BloodObsessionBookPower>(ctx, Owner.Creature, DynamicVars["Bleed"].IntValue,
            Owner.Creature, this);
    }
}

public sealed class SeventhBulletBook : AbnormalityBook
{
    internal const string PortraitAsset = "res://mod/abno_seventh_bullet_card.ctex";

    public SeventhBulletBook()
    {
        WithVar("Shot", 22, 6);
    }

    public override List<(string, string)> Localization => new CardLoc(
        "第七颗子弹",
        $"#本场战斗中，你的攻击牌每段伤害提高 {SeventhBulletBookPower.BonusPerHit} 点。" +
        $"每打出 {SeventhBulletBookPower.CycleLength} 张攻击牌，对所有敌人造成 {{Shot}} 点无视格挡的伤害。齐射使你失去 3 点生命。");

    public override string CustomPortraitPath => PortraitAsset;

    internal override async Task Activate(PlayerChoiceContext ctx)
    {
        await PowerCmd.Apply<SeventhBulletBookPower>(ctx, Owner.Creature, DynamicVars["Shot"].IntValue,
            Owner.Creature, this);
    }
}
