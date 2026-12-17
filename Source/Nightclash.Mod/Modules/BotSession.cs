using Nightclash.GameApi.Models;
using Nightclash.Mod.Models;
using Nightclash.Mod.Network;

namespace Nightclash.Mod.Modules;

// Match-local identities never become Steam account IDs. Slot numbers are local
// to a peer. The host assigns the life number shared by all peers.
internal sealed class BotSession : IDisposable
{
    sealed class Member(int team)
    {
        internal int Team => team;
        internal PlayerSlot? Slot;
        internal uint Life;
        internal BotController? Controller;
        internal long Tick = -1;
    }

    readonly Dictionary<ulong, Member> members;
    internal BotInputs Inputs { get; }
    bool disposed;

    internal BotSession(ulong room, int round, ulong host, ulong local, RoomTeams teams)
    {
        var roster = RoomTeams.Parse(teams.ToString());
        if (room == 0 || round <= 0 || !roster.Humans.Contains(host) || !roster.Humans.Contains(local) ||
            roster.Players.Count() > RoomMode.MaxPlayers || roster.Players.Distinct().Count() != roster.Players.Count())
            throw new ArgumentException("Invalid bot match roster");
        members = roster.Bots.ToDictionary(id => id, id => new Member(roster.TeamOf(id)!.Value));
        Inputs = new(room, round, host, local, roster);
    }

    internal bool Ready => !disposed && members.Count > 0 && members.Values.All(m => m.Slot != null);

    // Only accept a retained, independently controlled player. Never take over
    // slot zero, a Steam peer, a replay, or a computer-controlled NPC.
    static bool Valid(PlayerSlot slot, SessionSlots snapshot) =>
        slot.Index > 0 && slot.Index < snapshot.Capacity && slot.SessionId is not (0 or ulong.MaxValue) &&
        slot is { Kind: PlayerSessionKind.Debug, LocalSerial: >= 0, IsMember: false, IsHost: false,
            HasGameData: true, SharedData: false, SharedSession: false, NetworkId: 0, Input: PlayerInputKind.Gamepad } &&
        snapshot.Occupied.Count(p => p.SessionId == slot.SessionId) == 1 &&
        snapshot.Occupied.Count(p => p.LocalSerial == slot.LocalSerial) == 1;

    internal bool Bind(ulong id, uint life, int index, int createdSerial, SessionSlots snapshot, bool replacing = false)
    {
        if (disposed || !members.TryGetValue(id, out var member) || (member.Slot != null) != replacing ||
            life <= member.Life || members.Values.Any(m => m != member && m.Slot?.Index == index))
            return false;
        var slot = snapshot.Occupied.FirstOrDefault(p => p.Index == index);
        if (slot == null || !Valid(slot, snapshot) || slot.LocalSerial != createdSerial ||
            !Inputs.Bind(id, life))
            return false;
        member.Slot = slot;
        member.Life = life;
        member.Tick = -1;
        member.Controller = Inputs.IsHost ? new(id, member.Team) : null;
        return true;
    }

    internal ulong Participant(int index, ulong sessionId)
    {
        if (Ready)
            foreach (var (id, member) in members)
                if (member.Slot is { } slot && slot.Index == index && slot.SessionId == sessionId)
                    return id;
        return 0;
    }

    internal void Reconcile(SessionSlots? snapshot)
    {
        foreach (var (id, member) in members)
            if (member.Slot is { } slot && (snapshot == null || !snapshot.Occupied.Contains(slot) || !Valid(slot, snapshot)))
                Release(id);
    }

    internal bool TryCommand(ulong id, uint life, long now, BotObservation self,
        ReadOnlySpan<VisiblePlayer> visible, out PlayerCommand command)
    {
        command = default;
        if (!Ready || !members.TryGetValue(id, out var m) || life != m.Life || now <= m.Tick)
            return false;
        m.Tick = now;
        if (m.Controller == null)
            return Inputs.TryRead(id, life, now, out command);
        command = m.Controller.Step(now, self, visible);
        return Inputs.Publish(id, life, command, now);
    }

    internal void Release(ulong id)
    {
        if (!members.TryGetValue(id, out var member) || member.Slot == null)
            return;
        Inputs.Unbind(id);
        member.Controller = null;
        member.Slot = null;
    }

    public void Dispose()
    {
        disposed = true;
        foreach (var id in members.Keys)
            Release(id);
    }
}
