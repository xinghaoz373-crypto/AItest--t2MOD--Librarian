using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Factories;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;
using T2Mod.Cards;
using T2Mod.Characters;

namespace T2Mod.Patching;

/// <summary>
/// 「奖励守门」—— **流派机制的落点**。
///
/// 规则（用户提出的拒绝采样）：卡牌奖励显示前检查，若这组里**没有本流派的牌**就重掷，
/// 最多 <see cref="MaxRerolls"/> 次；命中就采用新的这组，始终没命中就保持原样。
///
/// 实现完全走**官方 API，零 Harmony / 零 transpiler / 零反射**：
///   * 入口：<c>ModHelper.SubscribeForRunStateHooks</c>（见 <c>ModEntry</c>）把本模型挂进 run hook 循环；
///   * 钩子：<see cref="AbstractModel.TryModifyCardRewardOptions"/> ——
///     <c>CardFactory.CreateForReward(player, count, options)</c>（`CardFactory.cs:104`）在正常奖励
///     生成路径的末尾会调它，传进来的正是那 N 张牌，可增删改；
///   * 重掷：<c>CardFactory.CreateForReward(Player, int, CardCreationOptions)</c> 是 **public**，
///     直接再要一组即可。
///
/// ⚠️ **必须防递归**：`CardFactory.CreateForReward` 内部自己会再调
/// <c>Hook.TryModifyCardRewardOptions</c>（`:104`）→ 又回到本方法。用 <see cref="_rerolling"/>
/// 在重入时直接返回 <c>false</c>（不干预），于是内层只负责「老老实实生成一组」。
///
/// ⚠️ 本类是个独立的极简 <see cref="AbstractModel"/>（只有一个抽象成员 <c>ShouldReceiveCombatHooks</c>）。
/// **刻意不拿流派角色本身去订阅** —— 那会把角色变成通用 run hook 监听者，影响面过大。
/// </summary>
public sealed class LibrarianRewardGate : AbstractModel
{
    /// <summary>重掷上限（用户指定 10 次）。</summary>
    private const int MaxRerolls = 10;

    /// <summary>食指流派的筛选标签。与 <c>IndexFaction.MechanicTag</c> 保持一致。</summary>
    private const string IndexTag = "食指";

    /// <summary>防重入标志。奖励生成发生在同一线程，但用 ThreadStatic 更保险。</summary>
    [ThreadStatic]
    private static bool _rerolling;

    /// <summary>只在这些来源上生效（`Encounter` = 战后卡牌奖励）。</summary>
    private static readonly CardCreationSource[] ActiveSources =
    {
        CardCreationSource.Encounter,
    };

    public override bool ShouldReceiveCombatHooks => false;

    public override bool TryModifyCardRewardOptions(Player player,
                                                   List<CardCreationResult> cardRewardOptions,
                                                   CardCreationOptions creationOptions)
    {
        try
        {
            // 1) 重入（来自我们自己的重掷）→ 不干预，让内层老老实实生成
            if (_rerolling)
                return false;

            if (cardRewardOptions == null || cardRewardOptions.Count == 0)
                return false;

            // 2) 只对指定的来源生效
            if (Array.IndexOf(ActiveSources, creationOptions.Source) < 0)
                return false;

            // 3) 只有司书流派才需要守门
            if (player.Character is not LibrarianFactionBase faction)
                return false;

            var tag = faction.MechanicTag;
            if (string.IsNullOrEmpty(tag))
                return false;

            // 4) 这组里已经有本流派的牌 → 不动
            if (ContainsFactionCard(cardRewardOptions, tag))
                return false;

            // 5) 拒绝采样：重掷直到出现本流派的牌，最多 MaxRerolls 次
            _rerolling = true;
            try
            {
                for (var attempt = 1; attempt <= MaxRerolls; attempt++)
                {
                    var fresh = CardFactory
                        .CreateForReward(player, cardRewardOptions.Count, creationOptions)
                        .ToList();

                    if (ContainsFactionCard(fresh, tag))
                    {
                        cardRewardOptions.Clear();
                        cardRewardOptions.AddRange(fresh);
                        Log.Info($"[T2Mod] 奖励守门：第 {attempt} 次重掷后出现「{tag}」牌。", 2);
                        return true;
                    }
                }
            }
            finally
            {
                _rerolling = false;
            }

            // 6) 10 次都没刷出来 —— 保持原样（不阻断游戏）
            Log.Info($"[T2Mod] 奖励守门：重掷 {MaxRerolls} 次仍未出现「{tag}」牌，采用原始奖励。", 2);
            return false;
        }
        catch (Exception ex)
        {
            // 守门失败绝不能影响正常游戏
            Log.Error($"[T2Mod] 奖励守门出错（已忽略，采用原始奖励）: {ex}", 2);
            return false;
        }
    }

    /// <summary>
    /// 这组奖励里是否有匹配指定流派标签的书页卡。
    ///
    /// 生成卡（<see cref="LorPage"/>）看 <see cref="LorPage.HasTag"/> —— 同时看机制标签与来源势力
    /// （机制可能过于稀疏，例如「独一」全库仅 7 张 → 守门 10 次重掷仍有 51% 失败；
    /// 改用势力「食指」（17 张）可把失败率降到约 25%）。
    ///
    /// ⚠️ **手写卡也要算**（2026-09-26 修）：这十七张食指示威是 <see cref="T2Mod.Cards.IndexCard"/>、
    /// **不是 <see cref="LorPage"/>**，所以在此之前它们**从来不算作食指** ——
    /// 玩家会觉得「指令之意明明是食指的牌，却不算食指」。
    /// </summary>
    private static bool ContainsFactionCard(IEnumerable<CardCreationResult> cards, string tag)
    {
        foreach (var result in cards)
        {
            if (result?.Card is LorPage page && page.HasTag(tag))
                return true;

            // 手写卡：IndexCard 底下 19 个类，17 张食指示威算食指；
            // 乾/坤 是图书馆的卦象页（另外一个协会的），**不能**算进来，
            // 否则奖励守门会被两张充数用的 0 费能力牌蒙混过关。
            if (tag == IndexTag && result?.Card is IndexCard
                && result.Card is not Page701021 && result.Card is not Page701022)
                return true;
        }
        return false;
    }
}
