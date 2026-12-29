namespace Nightclash.GameApi.Models;

/// <summary>
/// The game's multiplayer lobby (the one Invite Members opens) as it is now.
/// </summary>
public class GameLobby
{
    /// <summary>
    /// This game holds a lobby now (it made one, or is in one it sees as held).
    /// </summary>
    public bool IsHeld { get; init; }

    /// <summary>
    /// How many players the lobby has, this one included.
    /// </summary>
    public int MemberCount { get; init; }

    /// <summary>
    /// Where the game is with its lobby, for the log: 3 = held; what the other values mean is UNKNOWN.
    /// </summary>
    public byte Step { get; init; }
}
