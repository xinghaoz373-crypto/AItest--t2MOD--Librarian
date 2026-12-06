using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using T2Mod.Cards;

namespace T2Mod.Powers;

public abstract class LibraryBookBadgePower(string key, string title, string effect, string art) : PageStatusPower
{
    internal string BookKey { get; } = key;
    protected override string TitleText => title;
    protected override string DescriptionText => effect;
    protected override string T2IconPath => $"res://mod/{art}.ctex";
    public override bool ShouldPlayVfx => false;

    internal override string? LiveDetails
    {
        get
        {
            if (Owner.GetPower<LibraryBookPower>() is not { } tracker)
                return null;
            var entries = tracker.EntriesFor(this).ToArray();
            return string.Join("\n\n", entries.Select((entry, i) =>
                (entries.Length > 1 ? $"第 {i + 1} 份\n" : "") + LibraryBookStatusText.Progress(entry)));
        }
    }

    internal static async Task<LibraryBookBadgePower?> Add(PlayerChoiceContext ctx, LibraryAbnormalityBook card)
    {
        var owner = card.Owner.Creature;
        var id = ModelDb.GetId(card.BadgeType);
        var canonical = ModelDb.GetByIdOrNull<LibraryBookBadgePower>(id);
        if (canonical == null)
            return null;
        await PowerCmd.Apply(ctx, canonical.ToMutable(), owner, 1, owner, card, silent: true);
        return owner.Powers.OfType<LibraryBookBadgePower>().FirstOrDefault(power => power.Id == id);
    }
}
