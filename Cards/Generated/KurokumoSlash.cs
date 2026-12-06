using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;

namespace T2Mod.Cards;

public static class KurokumoSlash
{
    public static bool IsSlash(CardModel? card) => card is LorPage page
        ? (page.ResolvingDie is { } die ? die == PageDieKind.Slash : page.HasSlash)
        : HasSlash(card);

    public static bool HasSlash(CardModel? card) => card?.Type == CardType.Attack && card switch
    {
        LorPage page => page.HasSlash,
        ContinuousSlashCard or CloneCopyCard or StrikeLibrarian or IndexStrike1 or IndexStrike2 or
            IndexStrike3 or IndexStrike4 or Page910001 or Page607022 => true,
        _ => false,
    };
}
