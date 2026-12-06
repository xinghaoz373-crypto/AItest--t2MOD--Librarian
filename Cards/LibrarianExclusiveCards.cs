using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using T2Mod.Characters;

namespace T2Mod.Cards;

internal static class LibrarianExclusiveCards
{
    internal static IEnumerable<CardModel> All() => LibrarySpecialRegistry.All();

    internal static bool IsExclusive(CardModel card) => card is ColorlessEgoAttack or AbnormalityBook
        || card is LorPage page && page.Has(PageSetting.NeutralFrame);

    internal static IEnumerable<CardModel> AvailableTo(Player player, IEnumerable<CardModel> cards)
        => player.Character is LibrarianFactionBase or LibrarianCharacter
            ? cards
            : cards.Where(card => !IsExclusive(card));
}
