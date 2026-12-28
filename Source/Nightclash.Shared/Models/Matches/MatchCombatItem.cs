namespace Nightclash.Shared.Models;

/// <summary>
/// Something that happened to a player in a match, as the admin pages show it.
/// </summary>
public sealed class MatchCombatItem
{
    /// <summary>
    /// What happened.
    /// </summary>
    public required CombatEventType Type { get; init; }

    /// <summary>
    /// The player it happened to.
    /// </summary>
    public required long SteamId { get; init; }

    /// <summary>
    /// Who killed, downed or revived them: a player or a bot (BotSteamId). Null when not known.
    /// </summary>
    public long? BySteamId { get; init; }

    /// <summary>
    /// The Arena round. Null in a Battle Royale.
    /// </summary>
    public int? Round { get; init; }

    /// <summary>
    /// When it happened.
    /// </summary>
    public required DateTime OccurredAt { get; init; }
}
