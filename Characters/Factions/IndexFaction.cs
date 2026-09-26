using MegaCrit.Sts2.Core.Models;
using T2Mod.Cards;
using T2Mod.Relics;

namespace T2Mod.Characters.Factions;

/// <summary>
/// 司书 · 食指派。
///
/// 主题是「独一」这一机制（数据里 7 张，**全部属于食指**），
/// 但**筛选标签取势力「食指」**（17 张）而非机制「独一」（7 张）——
/// 独一太稀疏，一组奖励只有 5.9% 命中，守门重掷 10 次仍有一半概率失败。详见 <see cref="MechanicTag"/>。
/// ⚠️ 骨架阶段「独一」**只是个标签**，尚未实现成实际状态（特效留待后续）。
/// </summary>
public sealed class IndexFaction : LibrarianFactionBase
{
    public override string FactionTitle => "司书 · 食指";

    public override string FactionDescription => "一切皆有指令。\n只需读，然后执行。";

    /// <summary>
    /// ⚠️ 筛选标签用**势力「食指」而不是机制「独一」**：
    /// 「独一」全库只有 7 张，占可抽取池（417 张）的 1.7%，一组奖励 3 张仅 5.9% 命中，
    /// 守门重掷 10 次仍有 **51%** 失败（实机日志已出现「重掷 10 次仍未出现」）。
    /// 「食指」势力有 17 张，失败率降到约 25%。
    /// 匹配口径见 <c>LorPage.HasTag</c>（机制标签与势力都认）。
    /// </summary>
    public override string MechanicTag => "食指";

    /// <summary>
    /// 基础牌：**8 个不同名**的指令打击1-4 / 指令防御1-4。
    ///
    /// ⚠️ 关键：专属遗物「指令」的终结效果要求「每场战斗用满 **6 张名称不同**的卡牌」，
    /// 而判重按 <c>ModelId</c> —— 4 张同名卡只算 1 个。若沿用 4× 司书打击 + 4× 司书防御，
    /// 开局牌组只有 4 个不同名（2 基础 + 2 招牌），前几场战斗根本触发不了。
    /// 拆成 8 个不同名后，开局牌组就有 10 个不同名，第一场战斗即可触发。
    /// 数值与共享底牌一致，只有名字不同（见 <see cref="IndexStrike1"/>）。
    /// </summary>
    protected override CardModel[] BasicCards() => new CardModel[]
    {
        ModelDb.Card<IndexStrike1>(),
        ModelDb.Card<IndexStrike2>(),
        ModelDb.Card<IndexStrike3>(),
        ModelDb.Card<IndexStrike4>(),
        ModelDb.Card<IndexDefend1>(),
        ModelDb.Card<IndexDefend2>(),
        ModelDb.Card<IndexDefend3>(),
        ModelDb.Card<IndexDefend4>(),
    };

    /// <summary>
    /// 招牌牌：
    /// * `Page605008` 剑刃解放-Ⅰ —— 0 费 4 伤害（原始骰子：斩击4~4）
    /// * <see cref="IndexAegisCard"/> 指令加护 —— 1 费技能，本回合每命中一次指令目标获得格挡
    ///
    /// 「指令所向」(`Page505001`) 已按用户要求**移出初始牌组**；它仍在卡池里
    /// （由 <see cref="LorPageRegistry"/> 统一列出），所以照常能出现在卡牌奖励中，
    /// 只是开局不再自带。
    ///
    /// 食指初始牌组共 **10 张、10 个不同名**（4 打击 + 4 防御 + 2 招牌），
    /// 够触发遗物的「6 张不同名」门槛。
    /// </summary>
    protected override CardModel[] SignatureCards() => new CardModel[]
    {
        ModelDb.Card<Page605008>(),
        ModelDb.Card<IndexAegisCard>(),
    };

    // ── 角色 UI 图标 ──────────────────────────────────────────────────
    // 素材：「食指苦行者」姿态图（用户提供），由 tools/build_char_icons.py 派生成
    // 立绘 / 暗剪影 / 顶部正方 / 白剪影四张，再经 build_ctex_pck.py 打包。
    //
    // ⛔ 只能换**图片槽位**。以下这些是**场景**（多数是 Spine 骨骼），静态姿态图替代不了，
    //    所以继续复用铁甲战士的：
    //      CustomVisualPath（战斗形象）、CustomTrailPath（卡牌拖尾）、
    //      CustomEnergyCounterPath、CustomRestSiteAnimPath、CustomMerchantAnimPath、
    //      CustomCharacterSelectBg、CustomIconPath（图标**场景**，与下面的图标**贴图**不同）
    //    代价：战斗中仍是铁甲战士的样子，但**选人界面、顶栏、地图**会变成食指苦行者。

    public override string? CustomCharacterSelectIconPath => "res://mod/char_select_librarian.ctex";

    public override string? CustomCharacterSelectLockedIconPath => "res://mod/char_select_librarian_locked.ctex";

    public override string? CustomIconTexturePath => "res://mod/char_icon_librarian.ctex";

    public override string? CustomIconOutlineTexturePath => "res://mod/char_icon_librarian_outline.ctex";

    public override string? CustomMapMarkerPath => "res://mod/char_icon_librarian.ctex";

    /// <summary>
    /// 起始遗物 —— 食指的**专属遗物「指令」**（<see cref="IndexDirectiveRelic"/>）：
    /// 每回合随机指定指令目标、对其伤害 +25%、击杀回血、每场战斗首次用 6 张不同名卡牌给「剑刃解放」。
    /// </summary>
    protected override RelicModel[] FactionRelics() => new RelicModel[]
    {
        ModelDb.Relic<IndexDirectiveRelic>(),
    };

    /// <summary>
    /// 遗物池：食指用它**自己的专属池**（<see cref="IndexRelicPool"/>，= 共享池内容 + 食指专属遗物）。
    ///
    /// ⛔ 不能沿用基类的 `SharedRelicPool`：那样食指的专属遗物就不在任何池的 `AllRelicIds` 里，
    /// `RelicModel.Pool` 会抛异常（详见 <see cref="IndexRelicPool"/> 的注释）。
    /// 换成本池后，专属遗物既**能被解析**（在池里），又**只属于食指**（其他角色不指向此池）。
    /// </summary>
    public override RelicPoolModel RelicPool => ModelDb.RelicPool<IndexRelicPool>();
}
