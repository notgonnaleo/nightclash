namespace Nightclash.Shared.Models;

/// <summary>
/// Answer to a heartbeat.
/// </summary>
public sealed record PresenceResponse
{
    /// <summary>Seconds until the next heartbeat (the server can slow every game down without a release).</summary>
    public required int NextS { get; init; }
}
