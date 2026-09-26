using Godot;
using MegaCrit.Sts2.Core.Models;
using T2Mod.Cards;

namespace T2Mod.Characters;

/// <summary>
/// 司书专属卡池。
///
/// 写法照抄**原版 <c>IroncladCardPool</c>** 与已发布角色模组 **Ryoshu 的 <c>RyoshuCardPool</c>**：
/// 继承 <see cref="CardPoolModel"/>，在 <see cref="GenerateAllCards"/> 里**显式列出全部卡**。
///
/// ⛔ 为什么不用 BaseLib 的 <c>CustomCardPoolModel</c>（2026-09-26 实机踩坑）：
/// BaseLib 3.4.7 的 <c>CustomCardPoolModel.GenerateAllCards()</c> 返回
/// <c>Array.Empty&lt;CardModel&gt;()</c> —— 自定义池**一张卡都不自带**，完全依赖
/// <c>ModHelper.AddModelToPool</c> + <c>ConcatModelsFromMods</c> 注入。
/// 本项目原先「卡上标 <c>[Pool]</c> + ModEntry 里 <c>AddModel</c>」这条路**实测没把卡注入进去**，
/// 后果不是「少几张卡」而是连锁崩溃：
/// 池为空 → <c>CardModel.Pool</c>（CardModel.cs:299-318）对司书牌抛
/// <c>InvalidProgramException: Card ... is not in any card pool!</c> → 打断
/// <c>ModelDb.Preload()</c> 里 <c>foreach (card in AllCards) card.Pool</c> 的循环
/// → **整个 Preload 报废**。显式列卡不依赖任何注入时序，是原版自己就在用的做法。
///
/// <c>AllCards</c> 只含「某个池里的卡」+「各角色 <c>StartingDeck</c>」，所以池空时
/// 只有起始牌组里的打击/防御会暴露出来、其余 3 张对任何检查都隐身 —— 排查时别被日志只报
/// 2 张牌误导，那是「池是空的」的指纹，不是「只缺这 2 张」。
///
/// ⚠️ Basic 的打击/防御**必须列进来**：原版 <c>IroncladCardPool</c> 同样显式列了 Basic 的
/// <c>DefendIronclad</c>。卡在池里 ≠ 会进奖励 —— 奖励侧另由 <c>CardFactory</c> 按稀有度过滤
/// （<c>CardFactory.cs:47/72/223</c> 排除 <c>Basic</c>）。
///
/// ⚠️ 本类**不需要、也绝不应该**手动注册进 ModelDb：<c>ModelDb.Init</c>
/// （ModelDb.cs:423-432）会遍历 <c>AllAbstractModelSubtypes</c>（其中含
/// <c>ReflectionHelper.GetSubtypesInMods&lt;AbstractModel&gt;()</c>，即**模组 DLL 里的所有
/// AbstractModel 子类**）逐个 <c>Activator.CreateInstance</c> 注册 —— 本池由此自动进入 ModelDb。
/// 使用方一律通过 <c>ModelDb.CardPool&lt;LibrarianCardPool&gt;()</c> 查找。
/// ⛔ 绝不 <c>new</c>：那是对已注册 ID 的二次实例化，<c>AbstractModel</c> 构造函数
/// （AbstractModel.cs:76-87）会抛 <c>DuplicateModelException</c>。
/// </summary>
public class LibrarianCardPool : CardPoolModel
{
    /// <summary>卡池标识。参与原版资源路径拼接（如卡面图谱 atlases/card_atlas.sprites/&lt;Title&gt;/…）。</summary>
    public override string Title => "librarian";

    /// <summary>专属池，非无色。无色池的语义是「任何角色都能拿」，本池不是。</summary>
    public override bool IsColorless => false;

    /// <summary>牌组界面卡牌条目的主题色（司书的书页棕金）。</summary>
    public override Color DeckEntryCardColor => new Color("B08D57");

    /// <summary>
    /// 复用原版 ironclad 的能量图标（与「零美术占位、全套复用铁甲战士」的整体策略一致）。
    /// 指向自定义色名会得到一条**不存在**的图标路径，能量贴图为空。
    /// </summary>
    public override string EnergyColorName => "ironclad";

    /// <summary>
    /// 能量文字描边色。基类默认值（<c>5C5440</c>）是按自定义图标配的，
    /// 这里既然复用了 ironclad 的图标，就跟着用原版 ironclad 的描边色，
    /// 否则图标与描边不搭（基类注释要求「must blend with the energy icon」）。
    /// </summary>
    public override Color EnergyOutlineColor => new Color("802020");

    /// <summary>
    /// 卡框材质。基类会拼成 <c>res://materials/cards/frames/&lt;本值&gt;_mat.tres</c>；
    /// 复用铁甲战士的红色卡框（与角色美术占位策略一致）。
    /// </summary>
    public override string CardFrameMaterialPath => "card_frame_red";

    /// <summary>
    /// 本池的全部卡 —— **这是「大混池」**：所有流派共用同一个池，
    /// 流派之间的差异由「初始牌组 / 初始遗物 / 奖励守门」体现，**不再拆成独立卡池**。
    ///
    /// 卡池归属判定见 <c>CardModel.Pool</c>（CardModel.cs:299-318）：
    /// 遍历 <c>ModelDb.AllCardPools</c>，取第一个 <c>AllCardIds</c> 含该卡的池；
    /// 一个都没命中就抛 <c>InvalidProgramException</c>。
    /// </summary>
    protected override CardModel[] GenerateAllCards()
    {
        // 412 张图书馆书页卡由 tools/gen_cards.py 生成（见 LorPageRegistry）
        var cards = new List<CardModel>(LorPageRegistry.All());

        // 司书自己的底牌：Basic 的打击/防御，作为**全流派共享**的起始填充牌
        cards.Add(ModelDb.Card<StrikeLibrarian>());
        cards.Add(ModelDb.Card<DefendLibrarian>());

        // 食指的 8 张基础牌（指令打击1-4 / 指令防御1-4）。
        // ⚠️ 必须在池里：它们出现在 IndexFaction.StartingDeck 中，因此会进
        // `ModelDb.AllCards`（= 所有池的卡 + 各角色 StartingDeck），而 Preload 会对
        // AllCards 里每张卡读 `.Pool` —— 不在任何池里就会抛 InvalidProgramException
        // 并**打断整个 Preload**（2026-09-26 踩过，见 DEVELOPMENT_LOG §20）。
        cards.Add(ModelDb.Card<IndexStrike1>());
        cards.Add(ModelDb.Card<IndexStrike2>());
        cards.Add(ModelDb.Card<IndexStrike3>());
        cards.Add(ModelDb.Card<IndexStrike4>());
        cards.Add(ModelDb.Card<IndexDefend1>());
        cards.Add(ModelDb.Card<IndexDefend2>());
        cards.Add(ModelDb.Card<IndexDefend3>());
        cards.Add(ModelDb.Card<IndexDefend4>());

        // 食指示威的专属初始牌「指令加护」（Common，所以也在奖励池里）
        cards.Add(ModelDb.Card<IndexAegisCard>());

        // ⚠️ 食指示威的 17 张**手写卡**必须在这里显式列出：
        // 它们已从生成器排除（见 tools/gen_cards.py 的 SKIP_IDS），所以不再由
        // LorPageRegistry 带进来；但它们出现在起始牌组里 → 会进 `ModelDb.AllCards`
        // → Preload 会对每张卡读 `.Pool`，不在任何池里就抛异常并**打断整个 Preload**（§20）。
        cards.Add(ModelDb.Card<Page605008>());   // 剑刃解放-Ⅰ
        cards.Add(ModelDb.Card<Page605009>());   // 剑刃解放-Ⅱ
        cards.Add(ModelDb.Card<Page605010>());   // 剑刃解放-Ⅲ
        cards.Add(ModelDb.Card<Page605007>());   // 乱剑劈砍
        cards.Add(ModelDb.Card<Page505006>());   // 搜捕目标
        cards.Add(ModelDb.Card<Page505005>());   // 狂热信仰
        cards.Add(ModelDb.Card<Page505007>());   // 苦行之刃
        cards.Add(ModelDb.Card<Page605004>());   // 严穆代行
        cards.Add(ModelDb.Card<Page505002>());   // 执行指令
        cards.Add(ModelDb.Card<Page505001>());   // 指令所向
        cards.Add(ModelDb.Card<Page505003>());   // 残酷刑罚
        cards.Add(ModelDb.Card<Page605006>());   // 铁索捆缚
        cards.Add(ModelDb.Card<Page605003>());   // 一剑斩首
        cards.Add(ModelDb.Card<Page605005>());   // 全数歼灭
        cards.Add(ModelDb.Card<Page505004>());   // 指令之意
        cards.Add(ModelDb.Card<Page605001>());   // 斩尽杀绝
        cards.Add(ModelDb.Card<Page605002>());   // 激流送葬

        // ⛔ **必须至少有一张 `CardType.Power` 的牌**（2026-09-26 实机踩到：**进商店黑屏**）：
        // 商店固定有一个 Power 卡槽（`MerchantInventory._coloredCardTypes` =
        // Attack, Attack, Skill, Skill, **Power**），池里没有 Power 时
        // `CardFactory.CreateForMerchant` 会抛「Can't generate valid rarity for merchant card type Power」，
        // 整个商店房间异常 → 黑屏。
        // ⚠️ 这和 §19「池内不能全 Basic」是**同一类陷阱**：**池子必须覆盖游戏会点名的类别**
        //    （§19 点名的是稀有度，这里点名的是卡牌类型）。
        cards.Add(ModelDb.Card<Page701021>());   // 乾（0 费 Power）
        cards.Add(ModelDb.Card<Page701022>());   // 坤（0 费 Power）

        // ⛔ 池里**必须至少有一张非 `Basic` 的牌**：奖励抽稀有度的环绕循环是
        // Common→Uncommon→Rare→Common，**到不了 Basic**；若池内全是 Basic，
        // GetNextAllowedRarity 返回 None，CardFactory 直接抛 InvalidOperationException
        // —— 第一次普通战斗的卡牌奖励就崩（DEVELOPMENT_LOG §19）。
        // 现在池里有 395 张非 Basic 的书页卡，安全。
        // （历史上这里曾显式列 3 张「充奖励池」的 Common 牌 PageSlash/ChainPages/BindTome，
        //  2026-09-26 按用户要求删除。）

        return cards.ToArray();
    }
}
