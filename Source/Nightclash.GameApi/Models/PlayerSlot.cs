namespace Nightclash.GameApi.Models;

public enum PlayerSessionKind { Unavailable, Debug, Network, Null, Unknown }

/// <summary>A character in the player list and its independent session membership.</summary>
public sealed record PlayerSlot(int Index, ulong SessionId, PlayerSessionKind Kind, bool HasGameData,
    bool IsMember, bool IsHost);

public sealed record SessionSlots(int Capacity, int MemberCount, IReadOnlyList<PlayerSlot> Occupied);
