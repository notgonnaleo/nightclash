namespace Nightclash.Shared.Models;

/// <summary>
/// The `meta` part of a log upload (POST /v1/logs): who sends it and when the log was written.
/// </summary>
public sealed class LogUploadMeta
{
    /// <summary>
    /// The player's SteamID64.
    /// </summary>
    public required long SteamId { get; init; }

    /// <summary>
    /// When the log was last written on the player's PC. The lines of a log only have the time, not the day.
    /// </summary>
    public required DateTimeOffset CreatedAt { get; init; }
}
