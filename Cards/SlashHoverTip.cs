using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using T2Mod.Powers;

namespace T2Mod.Cards;

internal static class SlashHoverTip
{
    public static IEnumerable<IHoverTip> For(CardModel card)
    {
        if (card.IsMutable && card.Pile?.Type == PileType.Hand &&
            MassClash.Preview(card, card.Owner.Creature) is { } preview)
        {
            string key = ModelDb.Power<PageEmotionPower>().Id.Entry + ".mass.title";
            yield return new HoverTip(new LocString("powers", key), preview);
        }
        if (PageRuntime.SlashTipPrefix == null || !KurokumoSlash.HasSlash(card))
            yield break;

        string prefix = PageRuntime.SlashTipPrefix();
        yield return new HoverTip(new LocString("relics", prefix + "title"),
                                  new LocString("relics", prefix + "description"));
    }
}
