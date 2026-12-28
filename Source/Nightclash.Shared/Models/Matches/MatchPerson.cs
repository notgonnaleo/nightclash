namespace Nightclash.Shared.Models;

/// <summary>
/// The name of a player of a match.
/// </summary>
public sealed class MatchPerson
{
    /// <summary>
    /// The player's SteamID64.
    /// </summary>
    public required long SteamId { get; init; }

    /// <summary>
    /// The player's Steam name. Null until the mod or Steam told us.
    /// </summary>
    public string? Name { get; init; }
}
