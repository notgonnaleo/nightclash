namespace Nightclash.GameApi.Models;

public enum PlayerInputKind
{
    Missing,
    Unknown,
    WrongOwner,
    Gamepad,
    Network,
    Replay,
    Computer
}

public enum PlayerSessionKind
{
    Unavailable,
    Debug,
    Network,
    Null,
    Unknown
}

/// <summary>A character in the player list and its independent session membership.</summary>
public sealed record PlayerSlot(int Index, ulong SessionId, PlayerSessionKind Kind, bool HasGameData,
    bool IsMember, bool IsHost, ulong NetworkId, bool SharedData, bool SharedSession, PlayerInputKind Input, int? LocalSerial = null);

public sealed record SessionSlots(int Capacity, IReadOnlyList<ulong> Members, IReadOnlyList<PlayerSlot> Occupied)
{
    public int MemberCount => Members.Count;
}
