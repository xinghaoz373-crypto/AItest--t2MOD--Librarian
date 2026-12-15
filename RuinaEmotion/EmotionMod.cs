using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using T2Mod.Cards;
using T2Mod.Powers;

namespace T2Mod.Reception;

[ModInitializer(nameof(Initialize))]
public static class EmotionMod
{
    internal const string Rules = "每段直接攻击结算 1 枚情感硬币。打伤敌人或完全挡住攻击获得正面，被敌人打伤或攻击被完全挡住获得负面。每级依次需要 2、2、2、3、3 枚。";
    internal const string Adaptation = "普通牌指原版及其他模组的牌。按基础费用，0 费攻击为突刺，1 费为斩击，其余为打击。0 费格挡为闪避，其余为招架。写明基础攻击牌时，初始打击也能触发。";

    public static void Initialize()
    {
        PageRuntime.Install();
        PageRuntime.EmotionRules = Rules;
        PageRuntime.LevelAt = ReceptionState.LevelAt;
        FloorSelection.Register();
        new Harmony("sts2.RuinaEmotion").PatchAll(typeof(EmotionMod).Assembly);
    }
}

[HarmonyPatch(typeof(Hook), nameof(Hook.BeforeCombatStart))]
internal static class EmotionCombatStart
{
    private static async Task Postfix(Task __result, ICombatState? combatState)
    {
        await __result;
        if (combatState == null || CombatManager.Instance.IsOverOrEnding) return;
        foreach (var player in combatState.Players)
            await EmotionFloorPower.ApplyTo(new ThrowingPlayerChoiceContext(), player);
    }
}

[HarmonyPatch(typeof(Hook), nameof(Hook.AfterPlayerTurnStart))]
internal static class EmotionTurnStart
{
    private static async Task Postfix(Task __result, PlayerChoiceContext choiceContext, Player player)
    {
        await __result;
        if (!player.Creature.IsAlive || CombatManager.Instance.IsOverOrEnding) return;
        var rules = await EmotionFloorPower.ApplyTo(choiceContext, player);
        if (rules != null) ReceptionHud.Attach(rules.Reception);
    }
}

public sealed class EmotionFloorPower : PageStatusPower, IEmotionLevel
{
    private ReceptionState? _reception;
    internal ReceptionState Reception => _reception ??= new(this);
    protected override string T2IconPath => "res://mod/relic_directive.ctex";
    protected override string TitleText => "楼层情感";
    protected override string DescriptionText => "本局楼层固定。情感等级提升后从三张异想体书页中选择一张，立即生效。3、4、5 级各另选一张 E.G.O。首次费用最高为 3，消耗后每收集 10 枚新情感硬币回到弃牌堆。";
    public override bool ShouldPlayVfx => false;
    public override PowerStackType StackType => PowerStackType.Single;
    string IEmotionLevel.CoinDetails => Reception.EmotionText +
        "\n用累计正负情感差占比计算选页倾向。同阶中，情感值越接近倾向就越优先，同距离的书页等概率出现。";
    internal override string LiveDetails => $"{Reception.Progress}\n{Reception.EmotionText}\n" +
        (Reception.Chosen.Count == 0 ? "" : Reception.History + "。\n") +
        EmotionMod.Rules + "\n" + EmotionMod.Adaptation;

    protected override void DeepCloneFields()
    {
        base.DeepCloneFields();
        _reception = null;
    }

    internal static async Task<EmotionFloorPower?> ApplyTo(PlayerChoiceContext ctx, Player player)
    {
        var self = player.Creature;
        if (!self.IsAlive) return null;
        if (!self.HasPower<EmotionFloorPower>())
            await PowerCmd.Apply<EmotionFloorPower>(ctx, self, 1, self, null, silent: true);
        var rules = self.GetPower<EmotionFloorPower>();
        rules?.Reception.RestoreCoins(self.GetPowerAmount<PageEmotionPower>());
        return rules;
    }

    async Task IEmotionLevel.GainBonus(PlayerChoiceContext ctx, CardModel source, int amount)
    {
        for (int i = 0; i < amount; i++) await Gain(ctx, true, source);
    }

    private async Task Gain(PlayerChoiceContext ctx, bool positive, CardModel? source)
    {
        if (!Owner.IsAlive || CombatManager.Instance.IsOverOrEnding) return;
        if (Reception.Level < 5)
        {
            Reception.Coin(positive);
            await PowerCmd.Apply<PageEmotionPower>(ctx, Owner, 1, Owner, source, silent: true);
        }
        await LibraryEgoRechargePower.Earn(ctx, Owner, source, 1);
    }

    public override Task AfterDamageGiven(PlayerChoiceContext ctx, Creature? dealer, DamageResult result,
        ValueProp props, Creature target, CardModel? cardSource)
    {
        if ((dealer == Owner || dealer?.PetOwner == Owner.Player) && result.Receiver.Side != Owner.Side &&
            props.IsCardOrMonsterMove() && (result.UnblockedDamage > 0 || result.BlockedDamage > 0))
        {
            return Gain(ctx, result.UnblockedDamage > 0, cardSource);
        }
        return Task.CompletedTask;
    }

    public override Task AfterDamageReceived(PlayerChoiceContext ctx, Creature target, DamageResult result,
        ValueProp props, Creature? dealer, CardModel? cardSource)
    {
        if (result.Receiver == Owner && dealer != null && dealer.Side != Owner.Side &&
            props.IsCardOrMonsterMove() && (result.UnblockedDamage > 0 || result.BlockedDamage > 0))
        {
            return Gain(ctx, result.UnblockedDamage == 0, cardSource);
        }
        return Task.CompletedTask;
    }

    public override Task AfterPowerAmountChanged(PlayerChoiceContext ctx, PowerModel power, decimal amount,
        Creature? applier, CardModel? source)
    {
        if (power.Owner == Owner && power is PageEmotionPower && amount > 0)
            Reception.RestoreCoins(power.Amount);
        return Task.CompletedTask;
    }
}
