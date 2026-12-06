using BaseLib.Abstracts;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using T2Mod.Powers;

namespace T2Mod.Cards;

public sealed class KeyFairyCard : ConstructedCardModel
{
    public KeyFairyCard() : base(1, CardType.Attack, CardRarity.Token, TargetType.AnyEnemy, false, false)
    {
        WithDamage(6, 2);
        WithVar("Fairy", 2, 1);
        WithKeyword(CardKeyword.Exhaust);
        WithKeyword(CardKeyword.Ethereal);
        WithTip(typeof(SpiritPower));
    }

    public override string CustomPortraitPath => "res://mod/card_generic_attack.ctex";
    public override List<(string, string)> Localization => new CardLoc("妖精", "#造成 !D! 点伤害。施加 {Fairy} 层妖灵。");

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        var target = play.Target!;
        await DamageCmd.Attack(DynamicVars.Damage.BaseValue).FromCard(this, play).Targeting(target).Execute(ctx);
        if (target.IsAlive) await PowerCmd.Apply<SpiritPower>(ctx, target, DynamicVars["Fairy"].IntValue, Owner.Creature, this);
        await PageCombat.GainEmotion(ctx, this);
    }
}

public sealed class KeyStanceCard : ConstructedCardModel
{
    public KeyStanceCard() : base(1, CardType.Skill, CardRarity.Token, TargetType.Self, false, false)
    {
        WithKeyword(CardKeyword.Exhaust);
        WithKeyword(CardKeyword.Ethereal);
    }

    public override bool GainsBlock => false;
    protected override bool IsPlayable => !IsMutable || Owner.Creature.GetPower<KeyPageStatusPower>()?.CanSwitch == true;
    public override string CustomPortraitPath => "res://mod/card_generic_defend.ctex";
    public override List<(string, string)> Localization => new CardLoc("切换架势",
        "#按斩击、突刺、打击、防御的顺序切换到下一架势。两回合后可再次切换。");

    protected override Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        Owner.Creature.GetPower<KeyPageStatusPower>()?.SwitchStance();
        return Task.CompletedTask;
    }
}

public sealed class KeyDirectiveCard : ConstructedCardModel
{
    public KeyDirectiveCard() : base(0, CardType.Skill, CardRarity.Token, TargetType.Self, false, false)
    {
        WithKeyword(CardKeyword.Exhaust);
        WithKeyword(CardKeyword.Ethereal);
    }

    protected override bool IsPlayable => !IsMutable || Owner.Creature.GetPower<KeyPageStatusPower>()?.CanUseDirective == true;
    public override string CustomPortraitPath => "res://mod/page_611042_card.ctex";
    public override List<(string, string)> Localization => new CardLoc("传令员的指令",
        "#随机获得 1 临时力量、2 守护、抽 1 张牌或获得 1 能量。四种结果概率各 25%，每回合只能使用一张指令。");

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        var owner = Owner.Creature;
        if (owner.GetPower<KeyPageStatusPower>() is not { CanUseDirective: true } power) return;
        power.SpendDirective();
        switch (Owner.RunState.Rng.CombatCardGeneration.NextInt(4))
        {
            case 0: await PowerCmd.Apply<DirectiveStrengthPower>(ctx, owner, 1, owner, this); break;
            case 1: await PowerCmd.Apply<GuardPower>(ctx, owner, 2, owner, this); break;
            case 2: await CardPileCmd.Draw(ctx, 1, Owner); break;
            default: await PlayerCmd.GainEnergy(1, Owner); break;
        }
    }
}
