using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using T2Mod.Relics;

namespace T2Mod.Cards;

internal static class SlashHoverTip
{
    public static IEnumerable<IHoverTip> For(CardModel card)
    {
        if (!KurokumoSlash.HasSlash(card))
            yield break;

        string prefix = ModelDb.Relic<SayoKeyPage>().Id.Entry + ".slash.";
        yield return new HoverTip(new LocString("relics", prefix + "title"),
                                  new LocString("relics", prefix + "description"));
    }
}
