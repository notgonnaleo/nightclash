using Nightclash.Shared.Models;

namespace Nightclash.Launcher.Models;

/// <summary>
/// A version of the mod the player can choose to play.
/// </summary>
public class ModVersion
{
    /// <summary>
    /// Stable or beta.
    /// </summary>
    public required ReleaseChannel Channel { get; init; }

    /// <summary>
    /// The number of the version, such as "0.4.0".
    /// </summary>
    public required string Number { get; init; }
}
