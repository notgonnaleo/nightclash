namespace Nightclash.Shared.Models;

/// <summary>
/// A finished match, sent once by every game that played it (POST /v1/matches).
/// </summary>
public sealed class MatchRequest
{
    /// <summary>The same in every game of the match: drawn by whoever started it (the queue lobby's owner, the room's owner).</summary>
    public required Guid MatchGuid { get; init; }
    /// <summary>The Steam lobby the match started from: the queue's lobby, or the room's (the same for every match of that room).</summary>
    public required long SteamLobbyId { get; init; }
    public required MatchMode Mode { get; init; }
    public required MatchOrigin Origin { get; init; }
    /// <summary>Players per team: 1 solo, 2 duo, 3 trio. A custom room's match: its biggest team, up to 5.</summary>
    public required int TeamSize { get; init; }
    /// <summary>How many players started the match.</summary>
    public required int PlayerCount { get; init; }
    public string? ModVersion { get; init; }
    public required DateTimeOffset StartedAt { get; init; }
    public required DateTimeOffset EndedAt { get; init; }
    public required MatchPlayer Player { get; init; }
    /// <summary>What happened to that player in the match, in order.</summary>
    public List<CombatEvent> CombatEvents { get; init; } = [];
    /// <summary>What happened in the match (rounds, its end, players who left), in order.</summary>
    public List<MatchEvent> MatchEvents { get; init; } = [];
}
