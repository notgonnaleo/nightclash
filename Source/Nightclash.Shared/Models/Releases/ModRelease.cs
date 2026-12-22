namespace Nightclash.Shared.Models;

/// <summary>
/// A published version of the mod, in the shape of the release.json every GitHub release holds. Our API answers with the same shape.
/// </summary>
public class ModRelease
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

    /// <summary>
    /// The zip with the mod.
    /// </summary>
    public required ReleaseFile Zip { get; init; }

    /// <summary>
    /// The Seamless Co-op everyone in a match needs.
    /// </summary>
    public required ReleaseSeamlessCoop SeamlessCoop { get; init; }
}
