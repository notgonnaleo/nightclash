namespace Nightclash.Mod.Models;

/// <summary>
/// A mode a custom match can be played in.
/// </summary>
/// <param name="Id">As the room's lobby data holds it.</param>
public sealed record RoomMode(string Id, string Name, int TeamSize)
{
    public static readonly RoomMode Arena1v1 = new("arena1", "Arena 1v1", 1);

    static readonly RoomMode[] All = [Arena1v1];

    public int Places => TeamSize * 2;

    public static RoomMode? Find(string id) => All.FirstOrDefault(mode => mode.Id == id);
}

public sealed record RoomPlayer(ulong SteamId, string Name, bool InTeamB, bool Ready, bool IsOwner);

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
        if (!Players.Any(player => player.InTeamB) || !Players.Any(player => !player.InTeamB))
            return "Waiting for a rival";
        RoomPlayer? notReady = Players.FirstOrDefault(player => !player.IsOwner && !player.Ready);
        return notReady is null ? null : $"Waiting for {notReady.Name} to be ready";
    }
}

/// <summary>
/// A room of the public list.
/// </summary>
public sealed record RoomListing(ulong Lobby, string OwnerName, RoomMode Mode, int Players);
