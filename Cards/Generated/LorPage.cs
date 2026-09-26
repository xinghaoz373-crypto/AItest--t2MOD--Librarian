using BaseLib.Abstracts;
using BaseLib.Utils;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;

namespace T2Mod.Cards;

/// <summary>
/// 「书页」卡的共同基类 —— **由 <c>tools/gen_cards.py</c> 从图书馆战斗书页数据生成的卡的基类**。
///
/// ⚠️ 本文件是**手写**的，生成器只覆盖 <c>Cards/Generated/Pages_*.cs</c>，不会动这里。
///
/// 设计：412 张生成卡在结构上完全同构（费用/类型/稀有度/目标/伤害/段数/格挡 + 卡名/卡面），
/// 所以把逻辑全放在这个基类里，每张生成卡只是三行——见 <c>Pages_*.cs</c>。
///
/// <see cref="Mechanics"/> 是**流派标签**（如「流血」「充能」），由
/// <see cref="T2Mod.Patching.LibrarianRewardGate"/> 用来判断「这组奖励里有没有本流派的牌」。
/// 骨架阶段这些标签**只用于筛选，不实现任何实际效果**（特效留待后续）。
/// </summary>
public abstract class LorPage : ConstructedCardModel
{
    private readonly TargetType _target;
    private readonly int _damage;
    private readonly int _hits;
    private readonly int _block;
    private readonly string _title;
    private readonly string _portrait;
    private readonly string _description;

    /// <summary>本卡携带的机制标签（对应数据里的 `效果分类` + `机制标签`）。</summary>
    public IReadOnlyList<string> Mechanics { get; }

    /// <summary>本卡的来源势力（数据里的 `势力` 列，如「食指」「残响乐团」；可能为空）。</summary>
    public string SourceFaction { get; }

    /// <summary>
    /// 本卡是否匹配某个流派筛选标签 —— **同时看机制标签与来源势力**。
    ///
    /// 为什么要两个维度：机制往往过于稀疏。例如「独一」全库只有 7 张
    /// （占可抽取池 417 张的 1.7%），一组奖励 3 张只有 5.9% 能命中，
    /// 守门重掷 10 次仍有 **51%** 失败；而「食指」这个势力有 17 张，失败率降到约 25%。
    /// 所以流派可以按机制筛（流血 55 张，够厚），也可以按势力筛（食指 17 张）。
    /// </summary>
    public bool HasTag(string tag)
    {
        if (string.IsNullOrEmpty(tag))
            return false;
        if (SourceFaction == tag)
            return true;
        foreach (var m in Mechanics)
        {
            if (m == tag)
                return true;
        }
        return false;
    }

    /// <param name="cost">费用（光芒消耗；4 以上已在生成时钳到 3）</param>
    /// <param name="damage">每次伤害（0 = 不造成伤害）</param>
    /// <param name="hits">伤害段数（damage &gt; 0 时生效）</param>
    /// <param name="block">格挡（0 = 不获得格挡）</param>
    /// <param name="faction">来源势力（数据里的 `势力`，可为空串）</param>
    protected LorPage(int cost, CardType type, CardRarity rarity, TargetType target,
                      int damage, int hits, int block,
                      string title, string portrait, string[] mechanics, string faction)
        : base(cost, type, rarity, target, true, false)
    {
        _target = target;
        _damage = damage;
        _hits = hits < 1 ? 1 : hits;
        _block = block;
        _title = title;
        _portrait = portrait;
        Mechanics = mechanics;
        SourceFaction = faction ?? string.Empty;

        if (_damage > 0)
            WithDamage(_damage, UpgradeAmount(_damage));
        if (_block > 0)
            WithBlock(_block, UpgradeAmount(_block));

        _description = BuildDescription(target, _damage, _hits, _block);
    }

    /// <summary>
    /// 升级增量。数据里没有升级信息，统一按「约基础值的 1/3、至少 +1」估算。
    /// ⚠️ 按 BaseLib 语义，<c>WithDamage(base, upgrade)</c> 的第二个参数是**增量**，不是升级后的值。
    /// </summary>
    private static int UpgradeAmount(int baseValue)
    {
        var amount = baseValue / 3;
        return amount < 1 ? 1 : amount;
    }

    /// <summary>
    /// 描述文本。<c>#</c> 前缀**必需**（本项目从未调用 <c>EnableSimpleLoc</c>，只有 <c>#</c> 开头的串才会走
    /// <c>Simplify()</c> 把 <c>!D!</c>/<c>!B!</c> 替换成实际数值）；换行用真实 <c>\n</c>。
    /// 骨架阶段**不加任何关键字**（关键字会自动往卡面追加文本，描述里不要手写）。
    /// </summary>
    private static string BuildDescription(TargetType target, int damage, int hits, int block)
    {
        var parts = new List<string>();

        if (damage > 0)
        {
            var who = target == TargetType.AllEnemies ? "对所有敌人" : "";
            parts.Add(hits > 1
                ? $"#{who}造成 !D! 点伤害 {hits} 次。"
                : $"#{who}造成 !D! 点伤害。");
        }

        if (block > 0)
            parts.Add("#获得 !B! 点格挡。");

        return parts.Count == 0 ? "#（骨架阶段无效果）" : string.Join("\n", parts);
    }

    public override List<(string, string)> Localization => new CardLoc(
        Title: _title,
        Description: _description
    );

    /// <summary>
    /// 卡面。⚠️ **必须**给：留空（null）时 BaseLib 的 patch 会回落到原版路径
    /// <c>atlases/card_atlas.sprites/&lt;池&gt;/&lt;entry&gt;.tres</c>，对自定义卡必然不存在 →
    /// 返回 null 后被取 <c>.ResourcePath</c> → NRE 打死战斗回合循环。
    /// </summary>
    public override string CustomPortraitPath => _portrait;

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        if (_damage > 0)
        {
            var attack = DamageCmd.Attack(DynamicVars.Damage.BaseValue).FromCard(this, play);

            // 群体攻击走 TargetingAllOpponents；单体走 Targeting(play.Target)
            // CombatState 声明为可空，但能打出牌就必然处于战斗中，故用 ! 断言非空
            attack = _target == TargetType.AllEnemies
                ? attack.TargetingAllOpponents(CombatState!)
                : attack.Targeting(play.Target!);

            await attack.WithHitCount(_hits).Execute(ctx);
        }

        if (_block > 0)
        {
            // 格挡必须用 CreatureCmd.GainBlock（BlockCmd 在 sts2.dll 里根本不存在）
            await CreatureCmd.GainBlock(Owner.Creature, DynamicVars.Block, play, fast: false);
        }
    }
}
