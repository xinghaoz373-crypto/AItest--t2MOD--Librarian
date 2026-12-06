using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using T2Mod.Cards;

namespace T2Mod.Powers;

public sealed class PageResolutionPower : PageStatusPower
{
    private readonly record struct Entry(string Source, string[] Lines);
    private const int MaxListedEntries = 3;
    private const int MaxListedLines = 16;
    private List<Entry> _recent = [];

    protected override string TitleText => "本幕书页结算";
    protected override string DescriptionText => "查看最近三条书页效果、反击或延迟结算记录。群攻附有拼点对比，下回合开始清空。";
    protected override string T2IconPath => "res://mod/eff_aegis.ctex";
    public override bool ShouldPlayVfx => false;

    internal override string LiveDetails => string.Join("\n\n", _recent.AsEnumerable().Reverse().Select(entry =>
        $"【{entry.Source}】\n" + string.Join("\n", entry.Lines.Take(MaxListedLines)) +
        (entry.Lines.Length > MaxListedLines ? $"\n另有 {entry.Lines.Length - MaxListedLines} 条结算。" : "")));

    protected override void DeepCloneFields()
    {
        base.DeepCloneFields();
        _recent = [];
    }

    internal static void AddLine(PagePlay state, string line) => state.Resolution.Add(line);

    internal static Task Publish(PagePlay state) => Record(state.Choice, state.Card, state.Resolution);

    internal static async Task Record(PlayerChoiceContext ctx, CardModel source, IEnumerable<string> lines)
    {
        var results = lines.ToArray();
        var owner = source.Owner.Creature;
        if (results.Length == 0 || owner.IsDead || CombatManager.Instance.IsOverOrEnding)
            return;
        var history = owner.GetPower<PageResolutionPower>() ??
            await PowerCmd.Apply<PageResolutionPower>(ctx, owner, 1, owner, source, silent: true);
        if (history == null)
            return;
        if (history._recent.Count == MaxListedEntries) history._recent.RemoveAt(0);
        history._recent.Add(new Entry(source.Title, results));
    }

    public override Task BeforeSideTurnStart(PlayerChoiceContext ctx, CombatSide side,
        IReadOnlyList<Creature> participants, ICombatState state)
        => participants.Contains(Owner) ? PowerCmd.Remove(this) : Task.CompletedTask;
}
