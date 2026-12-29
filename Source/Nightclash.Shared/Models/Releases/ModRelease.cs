namespace Nightclash.Shared.Models;

/// <summary>
/// A published version of the mod, in the shape of the release.json every GitHub release holds. Our API answers with the same shape.
/// </summary>
public class ModRelease : Release
{
    /// <summary>
    /// The zip with the mod.
    /// </summary>
    public required ReleaseFile Zip { get; init; }

    /// <summary>
    /// The Seamless Co-op everyone in a match needs.
    /// </summary>
    public required ReleaseSeamlessCoop SeamlessCoop { get; init; }
}
