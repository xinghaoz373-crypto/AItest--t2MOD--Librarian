using BaseLib.Abstracts;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;

namespace T2Mod.Powers;

public sealed class RedMistManifestationPower : T2Power
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    protected override string T2IconPath => "res://mod/page_607008_card.ctex";

    public override List<(string, string)> Localization => new PowerLoc(
        "殷红迷雾",
        "本场战斗，攻击的每段伤害提高 {Amount} 点。",
        "",
        []
    );

    public override decimal ModifyDamageAdditive(Creature? target, decimal amount, ValueProp props,
                                                Creature? dealer, CardModel? cardSource, CardPlay? cardPlay)
        => dealer == Owner && props.IsPoweredAttack() ? Amount : 0m;
}
