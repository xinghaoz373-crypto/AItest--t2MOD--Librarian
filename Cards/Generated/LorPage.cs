using BaseLib.Abstracts;
using BaseLib.Utils;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using T2Mod.Powers;

namespace T2Mod.Cards;

/// <summary>
/// 「书页」卡的共同基类 —— **由 <c>tools/gen_cards.py</c> 从图书馆战斗书页数据生成的卡的基类**。
///
/// ⚠️ 本文件是**手写**的，生成器只覆盖 <c>Cards/Generated/Pages_*.cs</c>，不会动这里。
///
/// <see cref="Mechanics"/> 是**流派标签**（如「流血」「充能」），由
/// <see cref="T2Mod.Patching.LibrarianRewardGate"/> 用来判断「这组奖励里有没有本流派的牌」。
/// 现在这些标签**同时用于生成实际效果**（见构造函数里的 effects 参数）。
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
    private readonly List<Effect> _effects;

    /// <summary>
    /// 是否带**拼点**（图书馆的「交锋/清算」）：打出时比较本卡总伤害与目标本回合的意图伤害，
    /// 高于则造成伤害并让目标的攻击作废，否则本卡不造成伤害。
    /// </summary>
    private readonly bool _clash;

    /// <summary>本卡携带的机制标签（对应数据里的 `效果分类` + `机制标签`）。</summary>
    public IReadOnlyList<string> Mechanics { get; }

    /// <summary>本卡的来源势力（数据里的 `势力` 列，如「食指」「残响乐团」；可能为空）。</summary>
    public string SourceFaction { get; }

    /// <summary>
    /// 本卡是否匹配某个流派筛选标签 —— **同时看机制标签与来源势力**。
    ///
    /// 为什么要两个维度：机制往往过于稀疏。例如「独一」全库只有 7 张，
    /// 一组奖励 3 张只有约 6% 能命中，守门重掷 10 次仍有 51% 失败；
    /// 而「食指」这个势力有 17 张，失败率降到约 25%。
    /// 消费方是 <see cref="T2Mod.Patching.LibrarianRewardGate"/>。
    /// ⚠️ 别删——删了奖励守门直接编译不过。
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

    /// <summary>一条效果：种类 + 数值 + 是否只在「独一」时生效。</summary>
    private readonly record struct Effect(EffectKind Kind, string VarName, bool UniqueOnly);

    /// <summary>
    /// 效果种类。**只放"映射到已有能力"的**——项目自己的 <see cref="IndexFragilePower"/> /
    /// <see cref="IndexBindPower"/>，以及原版的强弱状态与资源。
    /// 图书馆特有的机制（流血/充能/混乱…）在 <c>T2Mod.Powers</c> 里各有自己的 Power。
    /// </summary>
    private enum EffectKind
    {
        // 作用于自己
        Energy, Draw, Heal, Vigor, Strength, Dexterity, TempDexterity,
        Guard, Charge,
        // 作用于目标
        Weak, Fragile, Bind, Bleed, Burn, Smoke, Stagger, Tremor, Spirit, Corrosion,
    }

    /// <summary>
    /// 每种效果在描述里的措辞与占位符名。**占位符名不能重复**，两处同名效果会在构造时合并。
    /// 描述用 <c>{名字}</c> 而不是写死数字 —— 这样升级后卡面数字会自动跟着变
    /// （与手写卡的 <c>WithVar("Draw", 1, 1)</c> + <c>{Draw}</c> 写法一致）。
    /// </summary>
    private static readonly Dictionary<EffectKind, (string Var, Func<string> Text, int Up)> Table = new()
    {
        [EffectKind.Energy]        = ("EffectEnergy",        () => "获得 {EffectEnergy} 点能量。",              0),
        [EffectKind.Draw]          = ("EffectDraw",          () => "抽 {EffectDraw} 张牌。",                    1),
        [EffectKind.Heal]          = ("EffectHeal",          () => "回复 {EffectHeal} 点生命。",                1),
        [EffectKind.Vigor]         = ("EffectVigor",         () => "获得 {EffectVigor} 点活力。",               1),
        [EffectKind.Strength]      = ("EffectStrength",      () => "获得 {EffectStrength} 点力量。",            1),
        [EffectKind.Dexterity]     = ("EffectDexterity",     () => "获得 {EffectDexterity} 点敏捷。",           1),
        [EffectKind.TempDexterity] = ("EffectTempDexterity", () => "获得 {EffectTempDexterity} 点临时敏捷。",   1),
        [EffectKind.Weak]          = ("EffectWeak",          () => "施加 {EffectWeak} 层虚弱。",                1),
        [EffectKind.Fragile]       = ("EffectFragile",       () => "施加 {EffectFragile} 层易损。",             1),
        [EffectKind.Bind]          = ("EffectBind",          () => "施加 {EffectBind} 层束缚。",                1),
        // 图书馆机制（见 Powers/LorPowers.cs）
        [EffectKind.Guard]         = ("EffectGuard",         () => "获得 {EffectGuard} 层守护（受到的伤害减少等量）。", 1),
        [EffectKind.Charge]        = ("EffectCharge",        () => "获得 {EffectCharge} 层充能。",              0),
        [EffectKind.Bleed]         = ("EffectBleed",         () => "施加 {EffectBleed} 层流血。",               1),
        [EffectKind.Burn]          = ("EffectBurn",          () => "施加 {EffectBurn} 层烧伤。",                1),
        [EffectKind.Smoke]         = ("EffectSmoke",         () => "施加 {EffectSmoke} 层烟气。",               0),
        [EffectKind.Stagger]       = ("EffectStagger",       () => "施加 {EffectStagger} 层混乱。",             0),
        [EffectKind.Tremor]        = ("EffectTremor",        () => "施加 {EffectTremor} 层震颤。",              0),
        [EffectKind.Spirit]        = ("EffectSpirit",        () => "施加 {EffectSpirit} 层妖灵。",              1),
        [EffectKind.Corrosion]     = ("EffectCorrosion",     () => "施加 {EffectCorrosion} 层腐蚀。",           0),
    };

    /// <summary>解析 <c>"kind=amount"</c> 形式的效果说明（生成器产出）。</summary>
    private static readonly Dictionary<string, EffectKind> Kinds = new()
    {
        ["energy"] = EffectKind.Energy, ["draw"] = EffectKind.Draw, ["heal"] = EffectKind.Heal,
        ["vigor"] = EffectKind.Vigor, ["strength"] = EffectKind.Strength,
        ["dexterity"] = EffectKind.Dexterity, ["tempdex"] = EffectKind.TempDexterity,
        ["weak"] = EffectKind.Weak, ["fragile"] = EffectKind.Fragile, ["bind"] = EffectKind.Bind,
        ["guard"] = EffectKind.Guard, ["charge"] = EffectKind.Charge,
        ["bleed"] = EffectKind.Bleed, ["burn"] = EffectKind.Burn, ["smoke"] = EffectKind.Smoke,
        ["stagger"] = EffectKind.Stagger, ["tremor"] = EffectKind.Tremor,
        ["spirit"] = EffectKind.Spirit, ["corrosion"] = EffectKind.Corrosion,
    };

    /// <param name="cost">费用（光芒消耗；4 以上已在生成时钳到 3）</param>
    /// <param name="damage">每次伤害（0 = 不造成伤害）</param>
    /// <param name="hits">伤害段数（damage &gt; 0 时生效）</param>
    /// <param name="block">格挡（0 = 不获得格挡）</param>
    /// <param name="faction">来源势力（数据里的 `势力`，可为空串）</param>
    /// <param name="effects">效果声明，形如 <c>"draw=1"</c> / <c>"weak=2"</c>；
    /// 前缀 <c>u_</c> 表示**只在「独一」时生效**，如 <c>"u_draw=1"</c>。可为空数组。</param>
    protected LorPage(int cost, CardType type, CardRarity rarity, TargetType target,
                      int damage, int hits, int block,
                      string title, string portrait, string[] mechanics, string faction,
                      string[]? effects = null)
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
            WithDamage(_damage, UpgradeStep(_damage));
        if (_block > 0)
            WithBlock(_block, UpgradeStep(_block));

        _effects = ParseEffects(effects);
        _clash = (effects ?? Array.Empty<string>())
            .Any(e => e.TrimStart('u', '_') == "clash" || e == "clash");
        _description = BuildDescription(target, _damage, _hits, _block, _effects, _clash);
    }

    private List<Effect> ParseEffects(string[]? specs)
    {
        var byVar = new Dictionary<string, int>();
        var order = new List<string>();
        var meta = new Dictionary<string, (EffectKind, bool)>();

        foreach (var raw in specs ?? Array.Empty<string>())
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            var uniqueOnly = raw.StartsWith("u_", StringComparison.Ordinal);
            var body = uniqueOnly ? raw[2..] : raw;
            var eq = body.IndexOf('=');
            var name = eq < 0 ? body : body[..eq];
            var amount = eq < 0 ? 1 : (int.TryParse(body[(eq + 1)..], out var v) ? v : 1);
            if (amount <= 0) continue;
            if (!Kinds.TryGetValue(name, out var kind)) continue;

            var varName = Table[kind].Var;
            if (!byVar.ContainsKey(varName)) { byVar[varName] = 0; order.Add(varName); }
            byVar[varName] += amount;
            // 同一 var 只可能来自同一个 kind，uniqueOnly 取「或」不会有歧义
            meta[varName] = (kind, uniqueOnly || (meta.TryGetValue(varName, out var old) && old.Item2));
        }

        var list = new List<Effect>();
        foreach (var varName in order)
        {
            var (kind, uniqueOnly) = meta[varName];
            var amount = byVar[varName];
            WithVar(varName, amount, Table[kind].Up);
            list.Add(new Effect(kind, varName, uniqueOnly));
        }
        return list;
    }

    /// <summary>
    /// 升级增量。数据里没有升级信息，按**用户手写卡的实测手感**估算：
    /// 小数值给足 +3（与司书打击/司书防御的 6 → 9 一致），大数值按比例给到 +2~+6。
    /// ⚠️ 按 BaseLib 语义，<c>WithDamage(base, upgrade)</c> 的第二个参数是**增量**，不是升级后的值。
    /// </summary>
    private static int UpgradeStep(int baseValue)
    {
        if (baseValue <= 6) return 3;
        return Math.Min(6, Math.Max(2, (baseValue + 2) / 4));
    }

    /// <summary>
    /// 描述文本。<c>#</c> 前缀**必需**（本项目从未调用 <c>EnableSimpleLoc</c>，只有 <c>#</c> 开头的串才会走
    /// <c>Simplify()</c> 把 <c>!D!</c>/<c>!B!</c>/<c>{名字}</c> 替换成实际数值）；换行用真实 <c>\n</c>。
    /// 骨架阶段**不加任何关键字**（关键字会自动往卡面追加文本，描述里不要手写）。
    /// </summary>
    private static string BuildDescription(TargetType target, int damage, int hits, int block,
                                           List<Effect> effects, bool clash)
    {
        var parts = new List<string>();

        if (damage > 0)
        {
            var who = target == TargetType.AllEnemies ? "对所有敌人" : "";
            parts.Add(hits > 1
                ? $"#{who}造成 !D! 点伤害 {hits} 次。"
                : $"#{who}造成 !D! 点伤害。");
        }

        // 拼点要写在伤害之后、其余效果之前 —— 它修饰的正是上面那句伤害
        if (clash)
            parts.Add("#拼点：本卡总伤害高于目标本回合的攻击时，伤害生效并使其攻击失效；否则本卡不造成伤害。");

        if (block > 0)
            parts.Add("#获得 !B! 点格挡。");

        foreach (var e in effects)
        {
            if (e.UniqueOnly) continue;                 // 「独一」的那部分单独成句
            parts.Add("#" + Table[e.Kind].Text());
        }

        var uniques = effects.Where(e => e.UniqueOnly).ToList();
        if (uniques.Count > 0)
        {
            var inner = string.Join("", uniques.Select(e => Table[e.Kind].Text().TrimEnd('。') + "、"));
            parts.Add($"#若处于独一状态，{inner.TrimEnd('、')}。");
        }

        return parts.Count == 0 ? "#（无效果）" : string.Join("\n", parts);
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

    /// <summary>
    /// 读目标**本回合的意图伤害**（多段则取总和）。
    ///
    /// 用的是 <c>AttackIntent.GetTotalDamage</c> —— 这与敌人头顶那个意图图标
    /// 显示的数字**是同一条计算路径**（UI 侧的 <c>NCreature.UpdateIntent</c> 也走它），
    /// 所以玩家看到的数字和拼点用的数字必然一致。
    /// </summary>
    private static int IntentDamage(Creature foe)
    {
        var monster = foe.Monster;
        if (monster == null)
            return 0;

        var players = new List<Creature>();
        if (foe.CombatState != null)
            foreach (var p in foe.CombatState.Players)
                players.Add(p.Creature);

        var total = 0;
        foreach (var intent in monster.NextMove.Intents)
        {
            if (intent is AttackIntent attack)
                total += attack.GetTotalDamage(players, foe);
        }
        return total;
    }

    /// <summary>
    /// 让目标本回合的攻击作废：把它的下一个招式换成「什么也不做」的眩晕态。
    ///
    /// ⚠️ **必须传 <c>forceTransition: true</c>**。原版 <c>CreatureCmd.Stun</c> 与
    /// <c>IllusionPower</c> 都没传，于是撞上「本回合必须执行完才能换招」
    /// （<c>MustPerformOnceBeforeTransitioning</c>）的怪时会**静默失效** ——
    /// 而且眩晕特效照播，看上去像生效了其实没有。全库有 6 只怪踩这条。
    /// 代价是拿不到 <c>CreatureCmd.Stun</c> 内置的那层特效，换来确定性。
    /// </summary>
    private static void CancelMove(Creature foe)
    {
        var monster = foe.Monster;
        if (monster?.MoveStateMachine == null || foe.IsDead)
            return;

        var state = new MoveState("STUNNED_BY_CLASH", _ => Task.CompletedTask, new StunIntent())
        {
            FollowUpStateId = monster.MoveStateMachine.StateLog.Last().Id,
            MustPerformOnceBeforeTransitioning = true,
        };
        monster.SetMoveImmediate(state, forceTransition: true);
    }

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        var self = Owner.Creature;
        var foe = play.Target;
        var isUnique = IndexState.IsUnique(Owner);

        // ── 顺序有讲究：**先自身增益、再敌方减益、最后才结算伤害** ──
        // 这样「本卡自带的力量/易损」能吃到本卡的攻击上。用户手写的
        // 指令所向（先上易损再打）与苦行之刃（先扣自己力量再打）都是这个模式。

        // 自身增益
        foreach (var e in _effects)
        {
            if (e.UniqueOnly && !isUnique) continue;
            var amount = DynamicVars[e.VarName].IntValue;
            switch (e.Kind)
            {
                case EffectKind.Vigor:
                    await PowerCmd.Apply<VigorPower>(ctx, self, amount, self, this, false);
                    break;
                case EffectKind.Strength:
                    await PowerCmd.Apply<StrengthPower>(ctx, self, amount, self, this, false);
                    break;
                case EffectKind.Dexterity:
                    await PowerCmd.Apply<DexterityPower>(ctx, self, amount, self, this, false);
                    break;
                case EffectKind.TempDexterity:
                    await PowerCmd.Apply<DirectiveDexterityPower>(ctx, self, amount, self, this, false);
                    break;
                case EffectKind.Guard:
                    await PowerCmd.Apply<GuardPower>(ctx, self, amount, self, this, false);
                    break;
                case EffectKind.Charge:
                    await PowerCmd.Apply<ChargePower>(ctx, self, amount, self, this, false);
                    break;
            }
        }

        // 敌方减益（单体目标才有效；群体攻击的减益略过，避免一张卡对全场生效）
        if (foe != null)
        {
            foreach (var e in _effects)
            {
                if (e.UniqueOnly && !isUnique) continue;
                var amount = DynamicVars[e.VarName].IntValue;
                switch (e.Kind)
                {
                    case EffectKind.Weak:
                        await PowerCmd.Apply<WeakPower>(ctx, foe, amount, self, this, false);
                        break;
                    case EffectKind.Fragile:
                        await PowerCmd.Apply<IndexFragilePower>(ctx, foe, amount, self, this, false);
                        break;
                    case EffectKind.Bind:
                        await PowerCmd.Apply<IndexBindPower>(ctx, foe, amount, self, this, false);
                        break;
                    case EffectKind.Bleed:
                        await PowerCmd.Apply<BleedPower>(ctx, foe, amount, self, this, false);
                        break;
                    case EffectKind.Burn:
                        await PowerCmd.Apply<BurnPower>(ctx, foe, amount, self, this, false);
                        break;
                    case EffectKind.Smoke:
                        await PowerCmd.Apply<SmokePower>(ctx, foe, amount, self, this, false);
                        break;
                    case EffectKind.Stagger:
                        await PowerCmd.Apply<StaggerPower>(ctx, foe, amount, self, this, false);
                        break;
                    case EffectKind.Tremor:
                        await PowerCmd.Apply<TremorPower>(ctx, foe, amount, self, this, false);
                        break;
                    case EffectKind.Spirit:
                        await PowerCmd.Apply<SpiritPower>(ctx, foe, amount, self, this, false);
                        break;
                    case EffectKind.Corrosion:
                        await PowerCmd.Apply<CorrosionPower>(ctx, foe, amount, self, this, false);
                        break;
                }
            }
        }

        // 拼点：先比大小再决定打不打。**只门控伤害** —— 格挡/抽牌等其余效果照常结算，
        // 因为用户的原话是「小于等于不造成伤害（惩罚）」，惩罚只在伤害这一项上。
        //
        // ⚠️ 群体攻击**对每个单位独立判定**（用户 2026-09-26 确认）：逐个敌人比大小，
        // 赢哪个就打哪个、作废哪个，没赢的完全不受影响。
        // 另外群体攻击时 `play.Target` 是 **null**，必须走 `HittableEnemies`——
        // 照单体的写法走 `foe == null` 会让机制静默失效（生成出来的拼点卡恰好全是群体攻击）。
        var winners = new List<Creature>();
        if (_clash)
        {
            var myDamage = (int)DynamicVars.Damage.BaseValue * Math.Max(1, _hits);
            var candidates = _target == TargetType.AllEnemies
                ? (CombatState?.HittableEnemies ?? (IReadOnlyList<Creature>)Array.Empty<Creature>())
                : (foe != null ? new[] { foe } : Array.Empty<Creature>());

            var detail = new List<string>();
            foreach (var e in candidates)
            {
                var enemyDamage = IntentDamage(e);
                var won = myDamage > enemyDamage;
                if (won) winners.Add(e);
                detail.Add($"{e.Name} {enemyDamage}→{(won ? "胜" : "负")}");
            }
            Log.Info($"[T2Mod/Clash] {_title}：本卡 {myDamage}　{string.Join("　", detail)}");
        }

        if (_damage > 0)
        {
            if (!_clash)
            {
                // 非拼点卡：维持原行为 —— 群体一次打全体，单体打目标
                var attack = DamageCmd.Attack(DynamicVars.Damage.BaseValue).FromCard(this, play);
                attack = _target == TargetType.AllEnemies
                    ? attack.TargetingAllOpponents(CombatState!)
                    : attack.Targeting(play.Target!);
                await attack.WithHitCount(_hits).Execute(ctx);
            }
            else
            {
                // 拼点卡：**只打拼赢的目标**，逐个结算（所以群体攻击是 N 次单体攻击，
                // 不是一次全体攻击 —— 因为胜负是逐个判定的）
                foreach (var w in winners)
                {
                    await DamageCmd.Attack(DynamicVars.Damage.BaseValue).FromCard(this, play)
                        .Targeting(w).WithHitCount(_hits).Execute(ctx);
                }
            }
        }

        // 拼点赢了才作废敌人的攻击（输了就纯亏，这是设计意图）
        foreach (var winner in winners)
            CancelMove(winner);

        if (_block > 0)
        {
            // 格挡必须用 CreatureCmd.GainBlock（BlockCmd 在 sts2.dll 里根本不存在）
            await CreatureCmd.GainBlock(Owner.Creature, DynamicVars.Block, play, fast: false);
        }

        // 资源类放在最后：先结算伤害再抽牌/回能，避免抽到的新牌影响本次结算的观感
        foreach (var e in _effects)
        {
            if (e.UniqueOnly && !isUnique) continue;
            var amount = DynamicVars[e.VarName].IntValue;
            switch (e.Kind)
            {
                case EffectKind.Energy:
                    await PlayerCmd.GainEnergy(amount, Owner);
                    break;
                case EffectKind.Draw:
                    await CardPileCmd.Draw(ctx, amount, Owner);
                    break;
                case EffectKind.Heal:
                    await CreatureCmd.Heal(self, amount, true);
                    break;
            }
        }
    }
}
