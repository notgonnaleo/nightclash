namespace Nightclash.Launcher.Models;

/// <summary>
/// A Steam account that signed in to Steam on this PC.
/// </summary>
public class SteamAccount
{
    /// <summary>
    /// The account's 17-digit Steam ID.
    /// </summary>
    public required ulong SteamId { get; init; }

    /// <summary>
    /// The name it shows on Steam.
    /// </summary>
    public required string Name { get; init; }
}
