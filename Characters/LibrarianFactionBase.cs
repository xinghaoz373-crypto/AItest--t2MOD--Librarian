using BaseLib.Abstracts;
using Godot;
using MegaCrit.Sts2.Core.Animation;
using MegaCrit.Sts2.Core.Bindings.MegaSpine;
using MegaCrit.Sts2.Core.Entities.Characters;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.PotionPools;
using MegaCrit.Sts2.Core.Models.RelicPools;
using MegaCrit.Sts2.Core.Nodes.Combat;
using T2Mod.Cards;
using T2Mod.Patching;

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

    /// <summary>
    /// **战斗形象**：运行时构造食指苦行者的 Spine 骨架。
    ///
    /// ⚠️ 返回非 null 会**完全绕过** <c>CustomVisualPath</c> 的场景加载
    /// （BaseLib `CustomCharacterVisuals.cs` 的 prefix），所以不需要 `.tscn`。
    /// 构造失败时 <see cref="IndexAsceticVisuals.TryBuild"/> 返回 null，
    /// 于是回落到 <see cref="PlaceholderCharacterModel"/> 的铁甲战士形象 ——
    /// 失败只会「没换成」，不会把战斗搞崩。
    ///
    /// 覆盖在流派基类上 ⇒ 一次覆盖全部流派。选人立绘/顶栏图标/地图标记仍是各自
    /// 覆盖的图片槽位，与这里无关。
    /// </summary>
    public override NCreatureVisuals? CreateCustomVisuals() => IndexAsceticVisuals.TryBuild();

    /// <summary>
    /// **动画状态机**：把游戏的触发名接到我们骨架的动画名上。
    ///
    /// 为什么覆写 <c>GenerateAnimator</c> 而不是用 BaseLib 的
    /// <c>SetupCustomAnimationStates</c> + <c>SetupAnimationState(...)</c>：
    /// 后者**拿不到 `creature`**，因而做不到原版那套「低血量切 <c>low_health_loop</c>」
    /// 的条件分支（那条分支的判据是 <see cref="CharacterModel.IsLowHealth"/>，
    /// 需要 creature）。这个方法签名里就有 creature，可以逐句照抄原版
    /// <c>CharacterModel.GenerateAnimator</c>（CharacterModel.cs:245-265），只把动画名换成我们的。
    ///
    /// ⚠️ BaseLib 的 <c>GenerateAnimatorPatch</c> 是 prefix：它先调
    /// <c>SetupCustomAnimationStates</c>，**返回 null 时才会落到方法本体**。
    /// 我们没覆写那个，所以默认返回 null ⇒ 本体执行 ⇒ 走到这里。两条路不冲突。
    /// </summary>
    public override CreatureAnimator GenerateAnimator(MegaSprite controller, Creature creature)
    {
        var idle    = new AnimState("idle_loop", true);
        var lowHp   = new AnimState("low_health_loop", true);
        var die     = new AnimState("die");
        var relaxed = new AnimState("relaxed_loop", true);
        var revive  = new AnimState("revive");

        var animator = new CreatureAnimator(IsLowHealth(creature) ? lowHp : idle, controller);
        animator.AddAnyState("Idle", idle, () => !IsLowHealth(creature));
        animator.AddAnyState("Idle", lowHp, () => IsLowHealth(creature));
        animator.AddAnyState("Relaxed", relaxed);
        animator.AddAnyState("Dead", die);
        animator.AddAnyState("Revive", revive);

        // AnimationStates 是原版角色的那份：("cast","Cast") ("attack","Attack")
        // ("hurt","Hit") ("cast","PowerUp") —— 动画名与我们导出的完全一致，直接用。
        // 但 "Attack" 要跳过：它由下面三选一接管（见 RandomAttackPatch）。
        var count = 0;
        foreach (var (state, trigger) in AnimationStates)
        {
            if (trigger == IndexAttackVariants.SlashTrigger) continue;
            state.AddNextState(idle, () => !IsLowHealth(creature));
            state.AddNextState(lowHp, () => IsLowHealth(creature));
            animator.AddAnyState(trigger, state);
            count++;
        }

        // 三种攻击动作 —— 每次攻击随机播其中一个（斩击沿用原版触发器名）。
        // ⚠️ 这三个触发名是 RandomAttackPatch 的**作用域标记**：补丁靠
        // HasTrigger(AttackPierce) 认出"这是我们的 animator"，别只注册其中一两个。
        void AddVariant(string animName, string trigger)
        {
            var s = new AnimState(animName);
            s.AddNextState(idle, () => !IsLowHealth(creature));
            s.AddNextState(lowHp, () => IsLowHealth(creature));
            animator.AddAnyState(trigger, s);
        }

        AddVariant("attack_slash", IndexAttackVariants.SlashTrigger);
        AddVariant("attack_blunt", IndexAttackVariants.BluntTrigger);
        AddVariant("attack_pierce", IndexAttackVariants.PierceTrigger);

        // 被攻击但**没掉血**（完全格挡 / 闪开）时的反应。
        // ⚠️ 游戏在被完全挡下时**不发 "Hit"**（见 BlockedReactionPatch 的注释），
        // 所以这两个触发名是由我们自己的补丁发出来的，不是游戏发的。
        AddVariant("dodge", IndexReactionVariants.DodgeTrigger);
        AddVariant("guard", IndexReactionVariants.GuardTrigger);

        Log.Info($"[T2Mod/Spine] 动画状态机已接：{count} 个原版触发 + 三种随机攻击 "
                 + "+ Idle/Dead/Revive/Relaxed");
        return animator;
    }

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
