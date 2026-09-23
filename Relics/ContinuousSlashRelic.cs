using BaseLib.Abstracts;
using BaseLib.Utils;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.RelicPools;
using T2Mod.Cards;

namespace T2Mod.Relics;

/// <summary>
/// 连续切割（商店遗物）— 获得时，选择最多 5 张牌，将其变为「连续切割」卡牌。
/// </summary>
[Pool(typeof(SharedRelicPool))]
public class ContinuousSlashRelic : CustomRelicModel
{
    /// <summary>商店稀有度：只在商店中出现（MerchantInventory 每次固定刷一个 Shop 稀有度遗物格）。</summary>
    public override RelicRarity Rarity => RelicRarity.Shop;

    /// <summary>拥有「获得时」效果，用于标记不可交易。</summary>
    public override bool HasUponPickupEffect => true;

    public override List<(string, string)> Localization => new RelicLoc(
        "连续切割",
        "#获得时，选择最多 5 张牌，将其变为 *连续切割*。",
        "一刀，接着又一刀。"
    );

    // 遗物图标（.pck 内的 .ctex 资源，Godot 可加载的编译纹理格式）
    public override string PackedIconPath => "res://mod/continuous_slash.ctex";

    protected override string BigIconPath => "res://mod/continuous_slash.ctex";

    protected override string PackedIconOutlinePath => "res://mod/continuous_slash.ctex";

    public override async Task AfterObtained()
    {
        var selected = (await CardSelectCmd.FromDeckForTransformation(
            Owner,
            new CardSelectorPrefs(CardSelectorPrefs.TransformSelectionPrompt, 0, 5)
        )).ToList();

        foreach (var card in selected)
        {
            await CardCmd.TransformTo<ContinuousSlashCard>(card);
        }
    }
}
