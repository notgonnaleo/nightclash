namespace Nightclash.Shared.Models;

/// <summary>
/// Something that happened to the sending game's own player in a match (a combat_events row). Its place in the list is its seq.
/// </summary>
public sealed class CombatEvent
{
    public required CombatEventType Type { get; init; }
    /// <summary>The other player: who killed or downed them, or who revived them. A bot has its number (BotSteamId). Null when not known.</summary>
    public long? BySteamId { get; init; }
    /// <summary>The Arena round (1 = the first fight, a draw counts too). Null in a Battle Royale.</summary>
    public int? Round { get; init; }
    public required DateTimeOffset OccurredAt { get; init; }
}
