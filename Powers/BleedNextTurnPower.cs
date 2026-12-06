using BaseLib.Abstracts;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;

namespace T2Mod.Powers;

public sealed class BleedNextTurnPower : T2Power
{
    public override PowerType Type => PowerType.Debuff;
    public override PowerStackType StackType => PowerStackType.Counter;
    protected override string T2IconPath => "res://mod/eff_bleed.ctex";

    public override List<(string, string)> Localization => new PowerLoc(
        Title: "下回合流血",
        Description: "下回合开始时，获得 {Amount} 层流血。",
        SmartDescription: "",
        ExtraLoc: []
    );

    public override async Task AfterSideTurnStart(CombatSide side, IReadOnlyList<Creature> participants, ICombatState combatState)
    {
        if (!participants.Contains(Owner))
            return;

        await PowerCmd.Apply<BleedPower>(new ThrowingPlayerChoiceContext(), Owner, Amount, Applier, null);
        await PowerCmd.Remove(this);
    }
}
