using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;

namespace T2Mod.Reception;

// 沿用尖塔的战斗行动队列。界面只递交请求，战斗模型负责复核和发牌。
internal sealed class SelectPageAction(Player player, NetSelectPageAction request) : GameAction
{
    public override ulong OwnerId => player.NetId;
    public override GameActionType ActionType => GameActionType.CombatPlayPhaseOnly;
    public override INetAction ToNetAction() => request;

    protected override Task ExecuteAction()
    {
        var state = player.Creature.GetPower<EmotionFloorPower>()?.Reception;
        if (state == null || !state.CanAct) return Task.CompletedTask;
        if (request.Page == NetSelectPageAction.SetFloor && request.Level == 0)
        {
            FloorSelection.Set(player, request.Floor);
            state.Refresh();
            return Task.CompletedTask;
        }
        if (!FloorSelection.Known(player)) return Task.CompletedTask;
        return state.Choose(new GameActionPlayerChoiceContext(this), request.Floor, request.Page, request.Level);
    }
}

public struct NetSelectPageAction : INetAction
{
    internal int Floor;
    internal int Page;
    internal int Level;
    internal const int SetFloor = 31;

    public GameAction ToGameAction(Player player) => new SelectPageAction(player, this);

    public void Serialize(PacketWriter writer)
    {
        writer.WriteUInt((uint)Floor, 4);
        writer.WriteUInt((uint)Page, 5);
        writer.WriteUInt((uint)Level, 3);
    }

    public void Deserialize(PacketReader reader)
    {
        Floor = (int)reader.ReadUInt(4);
        Page = (int)reader.ReadUInt(5);
        Level = (int)reader.ReadUInt(3);
    }
}
