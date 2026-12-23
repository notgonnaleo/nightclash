using Nightclash.Shared.Models;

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

    /// <summary>
    /// False when the player turned the moving background off.
    /// </summary>
    public bool IsBackgroundAnimated { get; set; } = true;

    /// <summary>
    /// Which versions of the launcher the player gets. Null until they choose, or until the first update.
    /// </summary>
    public ReleaseChannel? LauncherChannel { get; set; }
}
