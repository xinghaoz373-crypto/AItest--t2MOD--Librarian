using BaseLib.Abstracts;
using Godot;
using MegaCrit.Sts2.Core.Entities.Characters;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.PotionPools;
using MegaCrit.Sts2.Core.Models.RelicPools;
using T2Mod.Cards;

namespace T2Mod.Characters;

/// <summary>
/// 司书**流派角色**的共同基类。
///
/// 设计（见 DESIGN_FACTIONS.md）：**所有流派共用同一个大混池**，流派之间的差异体现在
///   1. 起始牌组（<see cref="SignatureCards"/> 提供本流派的招牌牌）
///   2. 起始遗物（骨架阶段先统一复用铁甲战士的燃烧之血）
///   3. **奖励守门**（<see cref="MechanicTag"/> 用于筛选奖励，见 <c>LibrarianRewardGate</c>）
///
/// ⚠️ 本类是 abstract —— 抽象类型不会被 `ModelDb.Init` 实例化注册，只有具体流派才会。
///
/// ⚠️ 所有流派都 `HideFromVanillaCharacterSelect => true`：它们**不出现在原版选人列表里**，
/// 只通过「司书」那条 <c>CustomCharacterSelectEntry</c>（见 <see cref="LibrarianSelectEntry"/>）
/// 由玩家选定后 `SetCharacter` 生效。但**它们仍在 <c>ModelDb.AllCharacters</c> 里**，
/// 所以各自的卡池/遗物池照常注册（那个属性只过滤 UI 列表，不过滤 ModelDb）。
/// </summary>
public abstract class LibrarianFactionBase : PlaceholderCharacterModel
{
    // PlaceholderID 保持基类默认值 "ironclad"：美术全套复用铁甲战士资源。

    public override CharacterGender Gender => CharacterGender.Neutral;

    /// <summary>选人界面与战斗中的角色名配色（书页金）。</summary>
    public override Color NameColor => new Color("D4A94E");

    public override int StartingHp => 75;

    public override int StartingGold => 99;

    /// <summary>所有流派共用同一个**大混池**。</summary>
    /// <remarks>
    /// ⚠️ 必须是表达式体属性（惰性求值）：`ModelDb.Init` 按 HashSet 顺序构造模型，
    /// 构造函数期间别的模型可能还没构造，此时查找会抛 `ModelNotFoundException`。
    /// </remarks>
    public override CardPoolModel CardPool => ModelDb.CardPool<LibrarianCardPool>();

    public override RelicPoolModel RelicPool => ModelDb.RelicPool<SharedRelicPool>();

    public override PotionPoolModel PotionPool => ModelDb.PotionPool<SharedPotionPool>();

    /// <summary>
    /// 起始遗物 —— **各流派自己的专属遗物**（表达式体，惰性求值）。
    /// ⛔ **绝不能返回空列表**：`NCharacterSelectScreen.SelectCharacter`（:847/:880）
    /// 会无条件读 `StartingRelics[0]`，空数组会抛异常并打断选人流程，
    /// 导致**点司书却开局成上一个角色**（2026-09-26 实机踩到，见 DEVELOPMENT_LOG §21）。
    /// </summary>
    public override IReadOnlyList<RelicModel> StartingRelics => FactionRelics();

    /// <summary>本流派的专属起始遗物（**必须至少 1 个**，理由见 <see cref="StartingRelics"/>）。</summary>
    protected abstract RelicModel[] FactionRelics();

    /// <summary>⛔ 流派角色不出现在原版选人列表，只从「司书」条目进入。</summary>
    public override bool HideFromVanillaCharacterSelect => true;

    /// <summary>流派显示名（选人界面的流派按钮文字）。</summary>
    public abstract string FactionTitle { get; }

    /// <summary>流派说明（选人界面的一行描述）。</summary>
    public abstract string FactionDescription { get; }

    /// <summary>
    /// 本流派的**机制标签**（对应数据 `效果分类`/`机制标签` 里的值，如「流血」「独一」）。
    /// 奖励守门用它判断「这组奖励里有没有本流派的牌」。空字符串 = 不做筛选。
    /// </summary>
    public abstract string MechanicTag { get; }

    /// <summary>本流派的招牌牌（起始牌组里区别于其他流派的那几张）。</summary>
    protected abstract CardModel[] SignatureCards();

    /// <summary>
    /// 本流派的**基础牌**（4 张攻击 + 4 张防御）。
    ///
    /// ⚠️ 之所以抽象而不是全流派共用一套：基础牌用「4 张同名」还是「4 张不同名」，
    /// 取决于该流派有没有「按卡牌名称计数」的机制。食指的专属遗物要求
    /// 「每场战斗用满 6 张**名称不同**的卡牌」，所以它必须用 8 个不同名的基础牌
    /// （见 <see cref="IndexStrike1"/>）；
    /// 流血没有这类机制，沿用 4× 司书打击 + 4× 司书防御 即可。
    /// </summary>
    protected abstract CardModel[] BasicCards();

    /// <summary>
    /// 起始牌组 = 本流派基础牌（8 张） + 本流派招牌牌。
    /// 表达式体（惰性）—— 见 <see cref="CardPool"/> 的说明。
    /// </summary>
    public override IEnumerable<CardModel> StartingDeck => BasicCards().Concat(SignatureCards());

    /// <summary>
    /// 角色本地化。<see cref="CharacterLoc"/> 是 **14 个必填位置参数**的 record，一个都不能少。
    /// `titleObject` 与各 `pronoun*` / `possessive*` 是给需要格位变化的语言用的（中文与 title 相同）。
    /// </summary>
    public override List<(string, string)>? Localization => new CharacterLoc(
        Title: FactionTitle,
        TitleObject: FactionTitle,
        Description: FactionDescription,
        PronounObject: "他",
        PronounSubject: "他",
        PronounPossessive: "他的",
        PossessiveAdjective: "他的",
        AromaPrinciple: "[sine][red]书页翻动之声，便是我的呼吸。[/red][/sine]",
        EndTurnPingAlive: "请快些。",
        EndTurnPingDead: "……",
        EventDeathPrevention: "藏书阁还在等我回去。",
        GoldMonologue: "[sine]这些金币，够添置不少藏书了……[/sine]",
        CardsModifierTitle: "司书卡牌",
        CardsModifierDescription: "司书的卡牌现在会出现在奖励和商店中。"
    );
}
