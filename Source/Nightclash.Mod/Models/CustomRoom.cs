namespace Nightclash.Mod.Models;

/// <summary>
/// A mode a custom match can be played in, with the way it splits the players.
/// </summary>
/// <param name="Id">As the room's lobby data holds it.</param>
/// <param name="Split">The split as the room's screen calls it.</param>
/// <param name="TeamPlaces">The places of a team; null = the owner's room size decides: any split that leaves the other team a player.</param>
/// <param name="Recommended">The room size the mode starts with. Not a rule: the owner decides a custom match's size
/// (Leonardo 2026-12-14); minimum and maximum belong to the queue.</param>
public sealed record RoomMode(string Id, MatchMode Match, string Split, int TeamCount, int? TeamPlaces, int Recommended)
{
    /// <summary>
    /// Seamless Co-op's limit.
    /// </summary>
    public const int MaxPlayers = 6;
    public const int MinPlayers = 2;

    public static readonly RoomMode Arena = new("arena", MatchMode.Arena, "2 teams", 2, null, 2);
    public static readonly RoomMode Solo = new("br-solo", MatchMode.BattleRoyale, "Solo", MaxPlayers, 1, MaxPlayers);
    public static readonly RoomMode Duo = new("br-duo", MatchMode.BattleRoyale, "Duo", 3, 2, MaxPlayers);
    public static readonly RoomMode Trio = new("br-trio", MatchMode.BattleRoyale, "Trio", 2, 3, MaxPlayers);
    public static readonly RoomMode FreeForAll = new("ffa", MatchMode.FreeForAll, "Everyone alone", MaxPlayers, 1, MaxPlayers);

    static readonly RoomMode[] All = [Arena, Solo, Duo, Trio, FreeForAll];

    public string MatchName => Match switch
    {
        MatchMode.Arena => "Arena",
        MatchMode.FreeForAll => "Free-for-All",
        _ => "Battle Royale",
    };

    public string Name => Match == MatchMode.BattleRoyale ? $"{MatchName} {Split}" : MatchName;

    /// <summary>
    /// Short enough for a row of the list of rooms.
    /// </summary>
    public string ShortName => Match == MatchMode.BattleRoyale ? $"BR {Split}" : MatchName;

    public string Goal =>
        this == Solo ? "Everyone against everyone: the last one standing wins"
        : this == FreeForAll ? "Everyone against everyone: the first to win 2 rounds wins"
        : Match == MatchMode.Arena ? "The first team to win 2 rounds wins"
        : "The last team standing wins";

    /// <summary>
    /// The players have teammates, so they pick a team.
    /// </summary>
    public bool HasTeams => TeamPlaces != 1;

    public RoomMode NextMatch => Match switch
    {
        MatchMode.Arena => Solo,
        MatchMode.BattleRoyale => FreeForAll,
        _ => Arena,
    };

    /// <summary>
    /// The next split of the same match; the same one when there is no other.
    /// </summary>
    public RoomMode NextSplit
    {
        get
        {
            RoomMode[] splits = [.. All.Where(mode => mode.Match == Match)];
            return splits[(Array.IndexOf(splits, this) + 1) % splits.Length];
        }
    }

    public int PlacesIn(int roomSize) => TeamPlaces ?? roomSize - 1;

    public static RoomMode? Find(string id) => All.FirstOrDefault(mode => mode.Id == id);
}

/// <param name="Team">0 = Team A.</param>
public sealed record RoomPlayer(ulong SteamId, string Name, int Team, bool IsOwner)
{
    public bool IsBot => BotIds.IsBot(SteamId);
}

/// <summary>
/// The custom match room this player is in, as it is this tick (CustomRoomModule).
/// </summary>
/// <param name="Size">The most players it takes, the owner's choice.</param>
/// <param name="Teams">Who is in which team: only who the owner's game gave a place, a player who just entered is not here yet.</param>
/// <param name="Away">The names of the players who are not back from the last match.</param>
public sealed record CustomRoom(
    ulong Lobby, ulong Owner, string OwnerName, bool IsPrivate, RoomMode Mode, int Size, RoomTeams Teams, IReadOnlyList<RoomPlayer> Players,
    IReadOnlyList<string> Away)
{
    /// <summary>
    /// Bots have the places nobody took.
    /// </summary>
    public bool HasBots => Players.Any(player => player.IsBot);

    /// <summary>
    /// What the match still needs before the owner can start it, null when everything is there.
    /// </summary>
    public string? Missing() =>
        Players.Count < RoomMode.MinPlayers ? "Waiting for a rival"
        : Players.DistinctBy(player => player.Team).Count() < 2 ? "Everyone is in the same team"
        : Away.Count > 0 ? $"Waiting for {string.Join(", ", Away)} to come back from the match"
        : null;
}

/// <summary>
/// A room of the public list.
/// </summary>
public sealed record RoomListing(ulong Lobby, string OwnerName, RoomMode Mode, int Players, int Size);
