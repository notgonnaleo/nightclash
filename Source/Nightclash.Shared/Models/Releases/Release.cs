namespace Nightclash.Shared.Models;

/// <summary>
/// What every published version has, of the mod or of the launcher.
/// </summary>
public class Release
{
    /// <summary>
    /// The version, such as "0.4.7".
    /// </summary>
    public required string Version { get; init; }

    /// <summary>
    /// Stable or beta. A release.json without it is stable.
    /// </summary>
    public ReleaseChannel Channel { get; init; }

    /// <summary>
    /// The day it came out.
    /// </summary>
    public required DateOnly Published { get; init; }

    /// <summary>
    /// The patch notes.
    /// </summary>
    public string Notes { get; init; } = "";
}
