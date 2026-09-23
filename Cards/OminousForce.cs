using BaseLib.Abstracts;
using BaseLib.Utils;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models.CardPools;

namespace T2Mod.Cards;

/// <summary>
/// 不祥之力 — 0费 无色技能牌
/// 获得 3 点费用，下回合失去 3 点费用。
/// 升级后：获得「保留」。
/// </summary>
[Pool(typeof(ColorlessCardPool))]
public class OminousForceCard : ConstructedCardModel
{
    public OminousForceCard()
        : base(0, CardType.Skill, CardRarity.Uncommon, TargetType.Self, true, false)
    {
        WithEnergy(3, 0);                                      // 基础 3 能量，升级增量 0
        WithKeyword(CardKeyword.Retain, UpgradeType.Add);       // 升级后添加保留
    }

    public override List<(string, string)> Localization => new CardLoc(
        Title: "不祥之力",
        Description: "#获得 !E! 点费用。\n下回合失去 3 点费用。"
    );

    /// <summary>卡面（横版 .ctex）。</summary>
    public override string CustomPortraitPath => "res://mod/ominous_force_card.ctex";

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        // 立即获得 3 点能量（Owner 即 Player）
        await PlayerCmd.GainEnergy(3, Owner);

        // 施加「不祥之力」能力：下回合扣减能量
        await PowerCmd.Apply<EnergyDebtPower>(
            ctx, Owner.Creature,
            3,
            Owner.Creature, this, false
        );
    }
}

/// <summary>
/// 不祥之力 — 负面能力，下回合开始时扣除能量并移除自身。
/// </summary>
public class EnergyDebtPower : CustomPowerModel
{
    // ── 必须实现的抽象成员 ──
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override List<(string, string)> Localization => new PowerLoc(
        Title: "不祥之力",
        Description: "下回合开始时，失去 {Amount} 点费用。",
        SmartDescription: "",
        ExtraLoc: []
    );

    // 能力图标（规则与遗物一致：指向 .pck 内的 .ctex）
    public override string CustomPackedIconPath => "res://mod/ominous_force_power.ctex";
    public override string CustomBigIconPath => "res://mod/ominous_force_power.ctex";
    public override string CustomBigBetaIconPath => "res://mod/ominous_force_power.ctex";

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext ctx, Player player)
    {
        int amount = Amount; // 继承自 PowerModel
        if (amount > 0)
        {
            // 扣除能量
            await PlayerCmd.LoseEnergy(amount, player);

            // 层数归零，自动移除该能力
            await PowerCmd.ModifyAmount(ctx, this, -amount, Owner, null, false);
        }
    }
}
