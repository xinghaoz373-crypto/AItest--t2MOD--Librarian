using BaseLib.Abstracts;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Commands.Builders;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.CardPools;
using MegaCrit.Sts2.Core.Models.Powers;
using T2Mod.Powers;

namespace T2Mod.Cards;

/// <summary>司书的无色 E.G.O 攻击页在消耗后以情感硬币回充。</summary>
public abstract class ColorlessEgoAttack : ConstructedCardModel
{
    protected ColorlessEgoAttack(int cost, TargetType target, int damage, int upgrade)
        : base(cost, CardType.Attack, CardRarity.Rare, target, true, false)
    {
        WithDamage(damage, upgrade);
        WithKeyword(CardKeyword.Exhaust);
        WithTips(SlashHoverTip.For);
        WithTip(typeof(LibraryEgoRechargePower));
    }

    // 独立运行时仅给战斗内生成的模型提供牌框归属，绝不向公共池或角色池注入书页。
    public override CardPoolModel Pool => PageRuntime.HasLibrarian ? base.Pool : ModelDb.CardPool<TokenCardPool>();
    public override CardPoolModel VisualCardPool => ModelDb.CardPool<ColorlessCardPool>();

    protected sealed override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await PlayEgo(ctx, play);
        await LibraryEgoRechargePower.Register(ctx, this);
    }

    protected abstract Task PlayEgo(PlayerChoiceContext ctx, CardPlay play);

    protected AttackCommand Attack(CardPlay play) =>
        DamageCmd.Attack(DynamicVars.Damage.BaseValue).FromCard(this, play);

    protected (Creature Enemy, int Threshold, int Score)[] MassTargets(bool summation) => ActiveCombat.HittableEnemies
        .Select(enemy =>
        {
            var intent = PageCombat.ReadIntent(Owner.Creature, enemy);
            return (enemy, summation ? intent.Total : intent.Single,
                ContestScore(Owner.Creature, enemy));
        }).ToArray();

    internal int ContestScore(Creature self, Creature enemy) =>
        DynamicVars.Damage.IntValue + self.GetPowerAmount<StrengthPower>() +
        PageCombat.Speed(self) - 3 + PageRuntime.MassBoost(self, enemy, this);

    protected async Task<AttackCommand> StrikeEnemy(PlayerChoiceContext ctx, CardPlay play, Creature enemy,
                                                   int hits = 1, bool animate = true)
    {
        var attack = Attack(play).Targeting(enemy).WithHitCount(hits);
        if (!animate) attack.WithNoAttackerAnim();
        return await attack.Execute(ctx);
    }

    protected ICombatState ActiveCombat => CombatState!;

    protected Task<T?> Apply<T>(PlayerChoiceContext ctx, Creature target, int amount) where T : PowerModel
        => PowerCmd.Apply<T>(ctx, target, amount, Owner.Creature, this);
}

public sealed class Page910001 : ColorlessEgoAttack
{
    public Page910001() : base(3, TargetType.AllEnemies, 28, 6)
    {
        WithVar("Burn", 7, 2);
        WithVar("Fuel", 4, 1);
    }

    public override string CustomPortraitPath => "res://mod/ego_910001_card.ctex";
    public override List<(string, string)> Localization => new CardLoc(
        "终末之光",
        "#对全体清算。威力为本牌基础伤害加力量，再加速度减 3。对每个敌人与意图总伤比较，门槛至少为 4，有防御意图时至少为 9。严格超过时作废其行动，造成 !D! 点伤害并施加 {Burn} 层烧伤。已有烧伤则额外施加 {Fuel} 层。"
    );

    protected override async Task PlayEgo(PlayerChoiceContext ctx, CardPlay play)
    {
        var targets = MassTargets(summation: true);
        bool animate = true;
        var results = new List<string>();
        foreach (var (enemy, threshold, score) in targets)
        {
            if (score <= threshold)
            {
                results.Add($"清算 · {enemy.Name} · {score} 对 {threshold}，未超过，攻击不结算");
                continue;
            }
            int burn = DynamicVars["Burn"].IntValue;
            if (enemy.GetPowerAmount<BurnPower>() > 0)
                burn += DynamicVars["Fuel"].IntValue;
            bool interrupted = await LibraryPageTools.Stun(ctx, Owner.Creature, enemy, this);
            results.Add($"清算 · {enemy.Name} · {score} 对 {threshold}，拼赢" +
                (interrupted ? "，行动已作废" : "，行动未中断"));
            await StrikeEnemy(ctx, play, enemy, animate: animate);
            animate = false;
            if (enemy.IsAlive)
                await Apply<BurnPower>(ctx, enemy, burn);
        }
        await PageCombat.GainEmotion(ctx, this, targets.Any(target => target.Score > target.Threshold) ? 2 : 1);
        await PageResolutionPower.Record(ctx, this, results);
    }
}

public sealed class Page910018 : ColorlessEgoAttack
{
    public Page910018() : base(2, TargetType.AnyEnemy, 11, 2)
    {
        WithVar("Debuffs", 2, 1);
    }

    public override string CustomPortraitPath => "res://mod/ego_910018_card.ctex";
    public override List<(string, string)> Localization => new CardLoc(
        "赤瞳",
        "#造成 !D! 点伤害 2 次。若至少一段打穿格挡，对目标分别施加 {Debuffs} 层虚弱、束缚和易损。"
    );

    protected override async Task PlayEgo(PlayerChoiceContext ctx, CardPlay play)
    {
        var enemy = play.Target!;
        var attack = await Attack(play).Targeting(enemy).WithHitCount(2).Execute(ctx);
        if (!enemy.IsAlive || !attack.Results.SelectMany(hit => hit)
                                         .Any(result => result.Receiver == enemy && result.UnblockedDamage > 0))
            return;

        int amount = DynamicVars["Debuffs"].IntValue;
        await Apply<WeakPower>(ctx, enemy, amount);
        await Apply<IndexBindPower>(ctx, enemy, amount);
        await Apply<IndexFragilePower>(ctx, enemy, amount);
        await PageCombat.GainEmotion(ctx, this, 1);
    }
}

public sealed class Page910005 : ColorlessEgoAttack
{
    public Page910005() : base(2, TargetType.AllEnemies, 9, 2)
    {
        WithVar("Bind", 2, 1);
    }

    public override string CustomPortraitPath => "res://mod/ego_910005_card.ctex";
    public override List<(string, string)> Localization => new CardLoc(
        "翠枝",
        "#对全体交锋。威力为本牌基础伤害加力量，再加速度减 3。对每个敌人与最高单段意图比较，门槛至少为 3，有防御意图时至少为 6。严格超过时造成 !D! 点伤害 3 次，至少一段打穿格挡时施加 {Bind} 层束缚。"
    );

    protected override async Task PlayEgo(PlayerChoiceContext ctx, CardPlay play)
    {
        var targets = MassTargets(summation: false);
        bool animate = true;
        var results = new List<string>();
        foreach (var (enemy, threshold, score) in targets)
        {
            if (score <= threshold)
            {
                results.Add($"交锋 · {enemy.Name} · {score} 对 {threshold}，未超过，攻击不结算");
                continue;
            }
            results.Add($"交锋 · {enemy.Name} · {score} 对 {threshold}，拼赢并结算 3 段攻击");
            var attack = await StrikeEnemy(ctx, play, enemy, 3, animate);
            animate = false;
            if (enemy.IsAlive && attack.Results.SelectMany(hit => hit)
                .Any(result => result.Receiver == enemy && result.UnblockedDamage > 0))
                await Apply<IndexBindPower>(ctx, enemy, DynamicVars["Bind"].IntValue);
        }
        await PageCombat.GainEmotion(ctx, this, targets.Any(target => target.Score > target.Threshold) ? 2 : 1);
        await PageResolutionPower.Record(ctx, this, results);
    }
}

public sealed class Page910049 : ColorlessEgoAttack
{
    public Page910049() : base(2, TargetType.AllEnemies, 14, 3)
    {
        WithVar("Heal", 6, 2);
        WithVar("Guard", 4, 1);
    }

    public override string CustomPortraitPath => "res://mod/ego_910049_card.ctex";
    public override List<(string, string)> Localization => new CardLoc(
        "忏悔",
        "#所有友方各回复 {Heal} 点生命，清除一半混乱，并获得 {Guard} 层守护。对所有敌人造成 !D! 点伤害。"
    );

    protected override async Task PlayEgo(PlayerChoiceContext ctx, CardPlay play)
    {
        var allies = ActiveCombat.GetTeammatesOf(Owner.Creature).Where(ally => ally.IsAlive).ToArray();
        foreach (var ally in allies)
        {
            await CreatureCmd.Heal(ally, DynamicVars["Heal"].IntValue);
            if (ally.GetPower<StaggerPower>() is { Amount: > 0 } stagger)
                await PowerCmd.ModifyAmount(ctx, stagger, -((stagger.Amount + 1) / 2), Owner.Creature, this);
            await Apply<GuardPower>(ctx, ally, DynamicVars["Guard"].IntValue);
        }

        await Attack(play).TargetingAllOpponents(ActiveCombat).Execute(ctx);
        await PageCombat.GainEmotion(ctx, this, 1);
    }
}

public sealed class Page607022 : ColorlessEgoAttack
{
    public Page607022() : base(3, TargetType.AnyEnemy, 36, 7)
    {
        WithVar("Bleed", 7, 2);
    }

    public override string CustomPortraitPath => "res://mod/ego_607022_card.ctex";
    public override List<(string, string)> Localization => new CardLoc(
        "血雾弥漫",
        "#造成 !D! 点伤害。若打穿格挡，作废敌人的当前行动并立即施加 4 流血。它下回合再获得 {Bleed} 流血。"
    );

    protected override async Task PlayEgo(PlayerChoiceContext ctx, CardPlay play)
    {
        var enemy = play.Target!;
        var attack = await Attack(play).Targeting(enemy).Execute(ctx);
        if (!enemy.IsAlive || !attack.Results.SelectMany(hit => hit)
                                         .Any(result => result.Receiver == enemy && result.UnblockedDamage > 0))
            return;

        await Apply<BleedPower>(ctx, enemy, 4);
        await Apply<BleedNextTurnPower>(ctx, enemy, DynamicVars["Bleed"].IntValue);
        await LibraryPageTools.Stun(ctx, Owner.Creature, enemy, this);
        await PageCombat.GainEmotion(ctx, this, 2);
    }
}
