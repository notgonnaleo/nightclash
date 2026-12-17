namespace Nightclash.Shared.Models;

/// <summary>
/// Body of <c>POST /v1/presence</c>, the heartbeat (CLOUD.md §9). JSON is snake_case. Schema 1 (the Rust mod, v0.4.x) has only
/// the state and the version; schema 2 adds name, mode and team size.
/// </summary>
public sealed record PresenceRequest
{
    public required int Schema { get; init; }
    public required long SteamId { get; init; }
    public required PresenceState State { get; init; }
    public string? ModVersion { get; init; }

    /// <summary>The Steam name; null while Steam does not know it yet.</summary>
    public string? Name { get; init; }

    /// <summary>Null when the state has no mode (the menu).</summary>
    public GameMode? Mode { get; init; }

    /// <summary>Players per team of that mode, 1 to 3; null when not known.</summary>
    public int? TeamSize { get; init; }
}
