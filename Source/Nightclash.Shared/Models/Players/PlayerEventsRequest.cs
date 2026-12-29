namespace Nightclash.Shared.Models;

/// <summary>
/// The player's latest events, sent in a batch about once a minute (POST /v1/events).
/// </summary>
public sealed class PlayerEventsRequest
{
    public required long SteamId { get; init; }
    /// <summary>The Steam profile name.</summary>
    public string? GameName { get; init; }
    public string? ModVersion { get; init; }
    /// <summary>In the order they happened.</summary>
    public required List<PlayerEvent> Events { get; init; }
}
