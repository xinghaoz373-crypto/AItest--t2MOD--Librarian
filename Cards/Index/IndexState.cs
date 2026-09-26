using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using T2Mod.Powers;

namespace T2Mod.Cards;

/// <summary>
/// 食指示威的公共判定（手写卡共用）。
///
/// **「独一」的定义（用户确认）= 牌组里没有任何同名卡** —— 它是**构筑约束**，不是状态 buff。
/// 判重按 <c>ModelId</c>：同名卡的不同副本 Id 相同。
///
/// 设计上这正是食指的流派张力：开局牌组是 10 个不同名 → **开局即独一**；
/// 而卡牌奖励若拿到重复牌就会**破坏独一**，那些「如果处于独一状态」的加成就全没了。
/// 所以食指玩家要在「多拿强牌」与「保持无重名」之间权衡。
/// </summary>
public static class IndexState
{
    /// <summary>独一 = 牌组非空且没有任何同名卡。</summary>
    public static bool IsUnique(Player? player)
    {
        try
        {
            var cards = player?.Deck?.Cards;
            if (cards == null || cards.Count == 0)
                return false;   // 空牌组不算「独一」

            foreach (var group in cards.GroupBy(c => c.Id))
            {
                if (group.Count() > 1)
                    return false;
            }
            return true;
        }
        catch
        {
            // 判定失败一律当作「不满足」，绝不影响出牌
            return false;
        }
    }

    /// <summary>是否处于「剑刃解放」（那三张牌的打出条件）。</summary>
    public static bool HasBladeLiberation(Player? player)
    {
        try
        {
            return player?.Creature?.HasPower<BladeLiberationPower>() ?? false;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>目标是否为「指令目标」（专属遗物标记的那个）。</summary>
    public static bool IsDirectiveTarget(Creature? creature)
    {
        try
        {
            return creature?.HasPower<DirectiveTargetPower>() ?? false;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>当前手牌数。</summary>
    public static int HandCount(Player? player)
    {
        try
        {
            return player == null ? 0 : PileType.Hand.GetPile(player).Cards.Count;
        }
        catch
        {
            return 0;
        }
    }
}
