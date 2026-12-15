using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;

namespace T2Mod.Cards;

// 两个独立的模组都通过 extra_dlls 引用同一程序集。这里不引用任一模组的入口 DLL。
internal interface IEmotionLevel
{
    string CoinDetails { get; }
    Task GainBonus(PlayerChoiceContext ctx, CardModel source, int amount);
}

internal static class PageRuntime
{
    private static int _installed;

    internal static void Install()
    {
        if (Interlocked.Exchange(ref _installed, 1) == 0)
            new Harmony("sts2.RuinaPages").PatchAll(typeof(PageRuntime).Assembly);
    }

    internal static System.Reflection.Assembly? LibrarianAssembly;
    internal static string? EmotionRules;
    internal static Func<int,int> LevelAt = amount => Math.Min(5, amount / 4);
    internal static Func<Player, bool>? IsLibrarian;
    internal static bool HasLibrarian => IsLibrarian != null;
    internal static bool CanGenerate(Player player) =>
        IsLibrarian?.Invoke(player) == true || player.Creature.Powers.OfType<IEmotionLevel>().Any();

    internal static Func<Creature, int> BonusSpeed = _ => 0;
    internal static Func<Creature, int> SmokeRate = _ => 0;
    internal static Func<Creature, int?> ChargeCapacity = _ => null;
    internal static Func<Creature, Creature, CardModel, int> MassBoost = (_, _, _) => 0;
    internal static Func<Creature, Task> UnlockBlade = _ => Task.CompletedTask;
    internal static Func<int, LorPage> FindCombatPage = id =>
        LibrarySpecialRegistry.Find(id) as LorPage ?? throw new ArgumentOutOfRangeException(nameof(id));
    internal static Func<AbstractModel> TemporaryOrigin = () => ModelDb.Card<Page1100023>();
    internal static Func<CardModel, bool> OtherSlash = _ => false;
    internal static Func<string>? SlashTipPrefix;
}
