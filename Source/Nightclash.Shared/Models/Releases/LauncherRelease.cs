namespace Nightclash.Shared.Models;

/// <summary>
/// A published version of the launcher, in the shape of its release.json. Our API answers with the same shape.
/// </summary>
public class LauncherRelease : Release
{
    /// <summary>
    /// The launcher's exe.
    /// </summary>
    public required ReleaseFile File { get; init; }
}
