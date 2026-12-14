namespace Nightclash.Mod.Models;

/// <summary>
/// A mode a custom match can be played in.
/// </summary>
/// <param name="Id">As the room's lobby data holds it.</param>
/// <param name="TeamSize">The places a side starts with. Not a rule of the mode: the owner decides a custom match's size
/// (Leonardo 2026-12-14), which comes with matches of more than 2 players.</param>
public sealed record RoomMode(string Id, string Name, int TeamSize, MatchMode Match)
{
    public static readonly RoomMode Arena = new("arena", "Arena", 1, MatchMode.Arena);
    public static readonly RoomMode BattleRoyale = new("br", "Battle Royale", 1, MatchMode.BattleRoyale);

    static readonly RoomMode[] All = [Arena, BattleRoyale];

    /// <summary>
    /// In a Battle Royale everyone is on their own: no sides to pick.
    /// </summary>
    public bool HasTeams => Match == MatchMode.Arena;

    public RoomMode Next => All[(Array.IndexOf(All, this) + 1) % All.Length];

    public int Places => TeamSize * 2;

    public static RoomMode? Find(string id) => All.FirstOrDefault(mode => mode.Id == id);
}

public sealed record RoomPlayer(ulong SteamId, string Name, bool InTeamB, bool IsOwner);

/// <summary>
/// The custom match room this player is in, as it is this tick (CustomRoomModule).
/// </summary>
/// <param name="Players">Who the owner's game gave a place: a player who just entered is not here yet.</param>
public sealed record CustomRoom(ulong Lobby, ulong Owner, string OwnerName, bool IsPrivate, RoomMode Mode, IReadOnlyList<RoomPlayer> Players)
{
    /// <summary>
    /// What the match still needs before the owner can start it, null when everything is there.
    /// </summary>
    public string? Missing()
    {
        bool both = Players.Any(player => player.InTeamB) && Players.Any(player => !player.InTeamB);
        return both ? null : "Waiting for a rival";
    }
}

/// <summary>
/// A room of the public list.
/// </summary>
public sealed record RoomListing(ulong Lobby, string OwnerName, RoomMode Mode, int Players);
