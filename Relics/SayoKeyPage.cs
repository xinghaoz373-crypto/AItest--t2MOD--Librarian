using BaseLib.Abstracts;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using T2Mod.Cards;
using T2Mod.Powers;

namespace T2Mod.Relics;

/// <summary>紗世之页的「锋利一击」与「黑云道」，适配尖塔的逐段伤害结算。</summary>
public sealed class SayoKeyPage : CustomRelicModel
{
    private const string PageIconPath = "res://mod/sayo_key_page.ctex";
    internal const int BleedStacks = 3;
    internal const int DamageBonus = 4;

    public SayoKeyPage() : base(false) { }

    public override RelicRarity Rarity => RelicRarity.Starter;
    public override string PackedIconPath => PageIconPath;
    protected override string BigIconPath => PageIconPath;
    protected override string PackedIconOutlinePath => PageIconPath;

    public override List<(string, string)> Localization => new RelicLoc(
        "紗世之页",
        $"#锋利一击：你的斩击每次造成未被格挡的伤害，立即对敌人施加 {BleedStacks} 层流血。\n" +
        $"黑云道：你的斩击对已有流血的敌人每段伤害提高 {DamageBonus} 点。",
        "黑云会成员紗世的核心书页。",
        ("mass.title", "群攻预判"),
        ("slash.title", "斩击"),
        ("slash.description", "这张牌能触发紗世之页的锋利一击与黑云道。")
    );

    // 卡面预览也传入出牌者与牌源；状态反伤不带攻击标记。
    private bool IsOwnerSlash(Creature? dealer, ValueProp props, CardModel? cardSource) =>
        props.IsPoweredAttack() && dealer == Owner.Creature &&
        cardSource is { IsMutable: true } && cardSource.Owner == Owner && KurokumoSlash.IsSlash(cardSource);

    public override decimal ModifyDamageAdditive(Creature? target, decimal amount, ValueProp props,
                                                Creature? dealer, CardModel? cardSource, CardPlay? cardPlay)
    {
        if (target is { IsEnemy: true } && target.GetPowerAmount<BleedPower>() > 0 &&
            IsOwnerSlash(dealer, props, cardSource))
            return DamageBonus;

        return 0;
    }

    public override async Task AfterDamageGiven(PlayerChoiceContext choiceContext, Creature? dealer,
                                               DamageResult result, ValueProp props, Creature target,
                                               CardModel? cardSource)
    {
        // 伤害可被转移，按每段伤害记录里的实际承受者结算。
        var receiver = result.Receiver;
        if (result.UnblockedDamage <= 0 || !receiver.IsEnemy || !receiver.IsAlive ||
            !IsOwnerSlash(dealer, props, cardSource))
            return;

        Flash();
        await PowerCmd.Apply<BleedPower>(choiceContext, receiver, BleedStacks, dealer, cardSource);
    }
}
