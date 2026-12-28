namespace Nightclash.Server.Features.Logs;

/// <summary>
/// Where the zip of a log is.
/// </summary>
public sealed class LogFile
{
    /// <summary>
    /// The SteamID64 of the player who sent it.
    /// </summary>
    public required long SteamId { get; init; }

    /// <summary>
    /// The zip's name, such as "2026-12-28_19-10_(code).zip".
    /// </summary>
    public required string FileName { get; init; }

    /// <summary>
    /// The zip's place inside the folder of the uploads.
    /// </summary>
    public required string FilePath { get; init; }
}
