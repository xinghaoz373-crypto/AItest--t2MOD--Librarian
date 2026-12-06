using BaseLib.Abstracts;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.RelicPools;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Relics;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves.Runs;
using T2Mod.Characters.KeyPages;
using T2Mod.Powers;

namespace T2Mod.Relics;

public sealed class CustomKeyPageRelicPool : RelicPoolModel
{
    public override string EnergyColorName => "colorless";

    protected override IEnumerable<RelicModel> GenerateAllRelics() =>
        ModelDb.RelicPool<SharedRelicPool>().AllRelics.Append(ModelDb.Relic<CustomKeyPageRelic>());
}

public sealed class CustomKeyPageRelic : CustomRelicModel
{
    private const string CatalogIcon = "res://mod/eff_aegis.ctex";
    private Task? _configuring;
    private int[]? _transfers;

    public CustomKeyPageRelic() : base(false) { }

    [SavedProperty] public int SelectedPageId { get; private set; }
    [SavedProperty] public string TransferIds { get; private set; } = "";
    [SavedProperty] public bool LastStandUsed { get; internal set; }

    internal KeyPage? Page => KeyPageCatalog.FindPage(SelectedPageId);
    internal int[] Transfers => _transfers ??= TransferIds.Split(',', StringSplitOptions.RemoveEmptyEntries)
        .Select(text => int.TryParse(text, out int id) ? id : 0).Where(id => id != 0).ToArray();

    public override RelicRarity Rarity => RelicRarity.Starter;
    public override string PackedIconPath => CatalogIcon;
    protected override string BigIconPath => CatalogIcon;

    public override List<(string, string)> Localization => new RelicLoc(
        "核心书页编录",
        "开局选一张核心书页。保留固有被动，并自由转移可转移被动。点击遗物可查看本局配置。",
        "每场接待的第一步，是决定这本书由谁翻开。"
    );

    protected override IEnumerable<IHoverTip> ExtraHoverTips => IsMutable && Page is { } page
        ? [new HoverTip(Title, $"【{page.Title}】\n{page.CombatSummary}\n固有被动 {page.Innate.Length} 项，转移被动 {Transfers.Length} 项。")]
        : [];

    public override Task BeforeActEntered() => EnsureConfigured();
    public override Task AfterRoomEntered(AbstractRoom room) => EnsureConfigured();

    public override async Task BeforeCombatStart()
    {
        await EnsureConfigured();
        if (Page == null || Owner.Creature.IsDead) return;
        await PowerCmd.Apply<KeyPageStatusPower>(new ThrowingPlayerChoiceContext(), Owner.Creature,
            1, Owner.Creature, null, silent: true);
    }

    private Task EnsureConfigured()
    {
        if (Page != null) return Task.CompletedTask;
        if (_configuring is { IsCompleted: false }) return _configuring;
        return _configuring = Configure();
    }

    private async Task Configure()
    {
        var sync = RunManager.Instance.PlayerChoiceSynchronizer;
        uint choiceId = sync.ReserveChoiceId(Owner);
        List<int> selection;
        if (LocalContext.IsMe(Owner))
        {
            var chosen = await KeyPagePicker.Choose();
            if (chosen == null) return;
            selection = [.. chosen];
            sync.SyncLocalChoice(Owner, choiceId, PlayerChoiceResult.FromIndexes(selection));
        }
        else
        {
            using var waiting = KeyPagePicker.WaitForPlayer();
            selection = (await sync.WaitForRemoteChoice(Owner, choiceId)).AsIndexes();
        }

        if (KeyPageCatalog.FindPage(selection.FirstOrDefault()) is not { } page) return;
        _transfers = KeyPageCatalog.FilterTransfers(page, selection.Skip(1));
        TransferIds = string.Join(',', _transfers);
        SelectedPageId = page.Id;
        if (page.MaxHp > KeyPage.BaseHealth)
            await CreatureCmd.GainMaxHp(Owner.Creature, page.MaxHp - KeyPage.BaseHealth);
    }
}

[HarmonyPatch(typeof(NRelicInventory), "OnRelicClicked")]
internal static class InspectCustomKeyPageRelicPatch
{
    private static bool Prefix(RelicModel model)
    {
        if (model is not CustomKeyPageRelic { Page: { } page } relic) return true;
        KeyPagePicker.Inspect(page, relic.Transfers, relic.Owner.Creature.GetPower<KeyPageStatusPower>());
        return false;
    }
}

[HarmonyPatch(typeof(NPower), nameof(NPower._Ready))]
internal static class InspectKeyPageStatusPatch
{
    private static void Postfix(NPower __instance)
    {
        if (__instance.Model is not KeyPageStatusPower power) return;
        __instance.GuiInput += input =>
        {
            if (input is not InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false } ||
                power.Relic is not { Page: { } page } relic) return;
            KeyPagePicker.Inspect(page, relic.Transfers, power);
        };
    }
}
