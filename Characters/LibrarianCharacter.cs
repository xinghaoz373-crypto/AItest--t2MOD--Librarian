using BaseLib.Abstracts;
using Godot;
using MegaCrit.Sts2.Core.Entities.Characters;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.PotionPools;
using MegaCrit.Sts2.Core.Models.RelicPools;
using MegaCrit.Sts2.Core.Models.Relics;
using T2Mod.Cards;

namespace T2Mod.Characters;

/// <summary>
/// 司书 — 可玩角色（骨架版）。
///
/// 继承 <see cref="PlaceholderCharacterModel"/> 以**零自制美术**实现：
/// 基类把 creature_visuals、角色图标（顶栏/选人/地图标记）、能量计数器、商店与篝火动画、
/// 多人猜拳手臂贴图、选人背景、SFX 全部指向 <c>PlaceholderID</c>（默认 <c>"ironclad"</c>）的原版资源。
/// 骨骼动画与 UI 因此完全复用铁甲战士，连动画状态名（idle_loop / die / low_health_loop）都天然对齐。
///
/// 注册无需手动代码：<c>CustomCharacterModel</c> 构造函数自调
/// <c>CustomContentDictionary.AddCharacter(this)</c>，再经 BaseLib 的 <c>AddCustomCharacters</c>
/// postfix 挂到 <c>ModelDb.AllCharacters</c>，因此**自动出现在原版选人界面**
/// （BaseLib 的 HideVanillaCharacterSelectCharactersPatch 只隐藏显式声明隐藏的角色）。
/// 角色实例本身由 <c>ModelDb.Init</c> 扫描模组类型时自动创建。
/// </summary>
public class LibrarianCharacter : PlaceholderCharacterModel
{
    // PlaceholderID 保持基类默认值 "ironclad"：全套复用铁甲战士资源。

    /// <summary>
    /// ⛔ 已由「流派角色」取代（见 <see cref="LibrarianFactions"/> 与
    /// <see cref="LibrarianSelectEntry"/>），所以**从原版选人列表隐藏**，
    /// 免得列表里同时出现「司书」本体和「司书」流派条目两个按钮。
    ///
    /// 保留本类而不是删除：它是第一个实机跑通的司书角色（DEVELOPMENT_LOG §22），
    /// 作为「无流派」的基准版本留作对照与回退。
    /// ⚠️ 隐藏只影响 UI 列表；它仍在 <c>ModelDb.AllCharacters</c> 里，照常注册。
    /// </summary>
    public override bool HideFromVanillaCharacterSelect => true;

    public override CharacterGender Gender => CharacterGender.Neutral;

    /// <summary>选人界面与战斗中的角色名配色（书页金）。</summary>
    public override Color NameColor => new Color("D4A94E");

    public override int StartingHp => 75;

    public override int StartingGold => 99;

    // MaxEnergy 用基类默认值 3。

    /// <summary>
    /// 司书专属卡池。
    /// ⚠️ 必须是**表达式体属性**（惰性求值），照抄原版 Ironclad.cs:37 的写法 ——
    /// 不能写成字段初始化器或在构造函数里求值。原因：ModelDb.Init 用 Activator.CreateInstance
    /// 按 HashSet 迭代顺序构造所有模型，构造函数期间别的模型可能尚未构造，
    /// 此时调用 ModelDb.CardPool&lt;T&gt;() 会抛 ModelNotFoundException。
    /// 属性 getter 首次求值发生在 ModelDb.Preload()，那时所有池都已就绪。
    /// ⛔ 绝不 new —— 会对已注册 ID 二次实例化，抛 DuplicateModelException（全角色黑屏）。
    /// </summary>
    public override CardPoolModel CardPool => ModelDb.CardPool<LibrarianCardPool>();

    public override RelicPoolModel RelicPool => ModelDb.RelicPool<SharedRelicPool>();

    public override PotionPoolModel PotionPool => ModelDb.PotionPool<SharedPotionPool>();

    /// <summary>起始牌组：5 司书打击 + 4 司书防御 + 1 平心静气（复用已有卡作招牌）。</summary>
    public override IEnumerable<CardModel> StartingDeck => new CardModel[]
    {
        ModelDb.Card<StrikeLibrarian>(),
        ModelDb.Card<StrikeLibrarian>(),
        ModelDb.Card<StrikeLibrarian>(),
        ModelDb.Card<StrikeLibrarian>(),
        ModelDb.Card<StrikeLibrarian>(),
        ModelDb.Card<DefendLibrarian>(),
        ModelDb.Card<DefendLibrarian>(),
        ModelDb.Card<DefendLibrarian>(),
        ModelDb.Card<DefendLibrarian>(),
        ModelDb.Card<CalmMindCard>(),
    };

    /// <summary>
    /// 起始遗物。骨架阶段直接复用铁甲战士的「燃烧之血」（与全套复用铁甲战士美术的策略一致）。
    ///
    /// ⛔ **绝对不要返回空列表**（2026-09-26 实机踩到，且是选人界面点司书没反应的元凶）：
    /// `NCharacterSelectScreen.SelectCharacter`（NCharacterSelectScreen.cs:847 与 :880）
    /// 会**无条件**读 `characterModel.StartingRelics[0]` —— 没有判空、没有判长度。
    /// 原版角色的 `StartingRelics` 返回的是包装类型（自带 get_Item），空表也未必抛；
    /// 而 `Array.Empty&lt;RelicModel&gt;()` 是**真数组**，经 `IReadOnlyList&lt;T&gt;` 索引会走
    /// `SZArrayHelper.get_Item(0)` → 抛 `ArgumentOutOfRangeException`。
    /// 该异常打断 `SelectCharacter`，于是它后面那句
    /// `_lobby.SetLocalCharacter(characterModel)`（:863）**永远不执行**
    /// → 大厅里选中的仍是上一个角色 → **点司书却开局成铁甲战士**。
    ///
    /// 全 sts2 里只有这两处索引 `StartingRelics[`，给出非空列表即可根治。
    /// </summary>
    public override IReadOnlyList<RelicModel> StartingRelics => new RelicModel[]
    {
        ModelDb.Relic<BurningBlood>(),
    };

    /// <summary>
    /// 角色本地化。<see cref="CharacterLoc"/> 是 **14 个必填位置参数**的 record。
    /// titleObject / pronoun* / possessive* 是给需要格位变化的语言用的（中文与原形相同）。
    /// 文案参考原版 IRONCLAD 的对应条目撰写。
    /// </summary>
    public override List<(string, string)>? Localization => new CharacterLoc(
        Title: "司书",
        TitleObject: "司书",
        Description: "藏书阁的最后一位司书。\n以书页为刃，将知识本身化作力量。",
        PronounObject: "他",
        PronounSubject: "他",
        PronounPossessive: "他的",
        PossessiveAdjective: "他的",
        AromaPrinciple: "[sine][gold]书页翻动之声，便是我的呼吸。[/gold][/sine]",
        EndTurnPingAlive: "请快些。",
        EndTurnPingDead: "……",
        EventDeathPrevention: "藏书阁还在等我回去。",
        GoldMonologue: "[sine]这些金币，够添置不少藏书了……[/sine]",
        CardsModifierTitle: "司书卡牌",
        CardsModifierDescription: "司书的卡牌现在会出现在奖励和商店中。"
    );
}
