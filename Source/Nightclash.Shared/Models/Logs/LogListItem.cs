namespace Nightclash.Shared.Models;

/// <summary>
/// A log a player's launcher sent, as the admin pages show it.
/// </summary>
public sealed class LogListItem
{
    /// <summary>
    /// The log's number, to download it.
    /// </summary>
    public required long Id { get; init; }

    /// <summary>
    /// The SteamID64 of the player who sent it.
    /// </summary>
    public required long SteamId { get; init; }

    /// <summary>
    /// The player's Steam name. Null until the mod or Steam told us.
    /// </summary>
    public string? PlayerName { get; init; }

    /// <summary>
    /// True when it is what made the launcher close by mistake, not a log of the mod.
    /// </summary>
    public required bool IsLauncherCrash { get; init; }

    /// <summary>
    /// The size of the zip.
    /// </summary>
    public required int SizeBytes { get; init; }

    /// <summary>
    /// When the log was last written on the player's PC.
    /// </summary>
    public required DateTime CreatedAt { get; init; }
}
