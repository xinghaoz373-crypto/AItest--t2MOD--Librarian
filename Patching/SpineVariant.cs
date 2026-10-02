using System.Runtime.CompilerServices;
using MegaCrit.Sts2.Core.Animation;
using MegaCrit.Sts2.Core.Random;

namespace T2Mod.Patching;

/// <summary>
/// 「一组可以随机挑一个的触发名」——攻击动作和受击反应共用这套逻辑。
///
/// ⚠️ 不要把它换成纯随机：只有两三个选择时，纯随机会有 1/3~1/2 的概率
/// 连着播同一个，观感上像是"随机没生效"。所以按 animator 实例记住上次的选择，
/// 把它从候选里排除掉。
///
/// 随机源用 <see cref="Rng.Chaotic"/>（按挂钟播种），**不动战斗的随机种子**。
/// </summary>
internal sealed class SpineVariant
{
    private readonly string[] _triggers;
    private readonly ConditionalWeakTable<CreatureAnimator, StrongBox<string>> _last = new();

    public SpineVariant(params string[] triggers) => _triggers = triggers;

    /// <summary>
    /// 这组里**最后一个**触发名，用作「这是我们的 animator」的作用域标记
    /// （<c>RandomAttackPatch</c> 靠 `HasTrigger(Marker)` 认人）。
    /// ⚠️ 取的是最后一个，所以构造时把哪个名字放最后是有语义的 —— 别随意调换顺序。
    /// </summary>
    public string Marker => _triggers[_triggers.Length - 1];

    public string Pick(CreatureAnimator animator)
    {
        var box = _last.GetOrCreateValue(animator);
        var candidates = box.Value == null
            ? _triggers
            : _triggers.Where(t => t != box.Value).ToArray();
        if (candidates.Length == 0) candidates = _triggers;

        var picked = candidates[Rng.Chaotic.NextInt(candidates.Length)];
        box.Value = picked;
        return picked;
    }
}
