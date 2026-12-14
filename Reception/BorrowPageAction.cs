using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using T2Mod.Powers;

namespace T2Mod.Reception;

// 沿用尖塔的战斗行动队列。界面只递交请求，战斗模型负责复核和发牌。
internal sealed class BorrowPageAction(Player player, NetBorrowPageAction request) : GameAction
{
    public override ulong OwnerId => player.NetId;
    public override GameActionType ActionType => GameActionType.CombatPlayPhaseOnly;
    public override INetAction ToNetAction() => request;

    protected override Task ExecuteAction() =>
        player.Creature.GetPower<LibrarianCombatRulesPower>()?.Reception.Borrow(
            request.Floor, request.Page, request.Level, request.Bookmark) ?? Task.CompletedTask;
}

public struct NetBorrowPageAction : INetAction
{
    internal int Floor;
    internal int Page;
    internal int Level;
    internal bool Bookmark;

    public GameAction ToGameAction(Player player) => new BorrowPageAction(player, this);

    public void Serialize(PacketWriter writer)
    {
        writer.WriteUInt((uint)Floor, 4);
        writer.WriteUInt((uint)Page, 5);
        writer.WriteUInt((uint)Level, 3);
        writer.WriteBool(Bookmark);
    }

    public void Deserialize(PacketReader reader)
    {
        Floor = (int)reader.ReadUInt(4);
        Page = (int)reader.ReadUInt(5);
        Level = (int)reader.ReadUInt(3);
        Bookmark = reader.ReadBool();
    }
}
