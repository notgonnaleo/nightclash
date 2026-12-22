namespace Nightclash.Launcher.Models;

/// <summary>
/// The versions on this PC, in words for the player: what we ask for when somebody needs help.
/// </summary>
public class InstalledVersions
{
    /// <summary>
    /// This launcher.
    /// </summary>
    public required string Launcher { get; init; }

    /// <summary>
    /// The mod, or that it is not installed.
    /// </summary>
    public required string Mod { get; init; }

    /// <summary>
    /// Seamless Co-op. Its file does not say its version, so this has the start of the file's hash: two players with the same one
    /// have the same version.
    /// </summary>
    public required string SeamlessCoop { get; init; }
}
