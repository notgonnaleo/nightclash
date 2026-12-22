namespace Nightclash.Launcher.Models;

/// <summary>
/// What the launcher remembers between two starts.
/// </summary>
public class LauncherSettings
{
    /// <summary>
    /// The game's folder the player chose by hand. Null while Steam's libraries are enough to find it.
    /// </summary>
    public string? GameDirectory { get; set; }
}
