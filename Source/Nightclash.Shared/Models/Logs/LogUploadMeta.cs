namespace Nightclash.Shared.Models;

/// <summary>
/// The `meta` part of a log upload (POST /v1/logs): who sends it and when its zip was made.
/// </summary>
public sealed class LogUploadMeta
{
    /// <summary>
    /// The player's SteamID64.
    /// </summary>
    public required long SteamId { get; init; }

    /// <summary>
    /// When the zip was made on the player's PC. It can be older than the upload: a failed one is sent again later.
    /// </summary>
    public required DateTimeOffset CreatedAt { get; init; }
}
