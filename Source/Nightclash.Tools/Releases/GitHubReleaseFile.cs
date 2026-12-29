namespace Nightclash.Tools.Releases;

/// <summary>
/// A file of a GitHub release.
/// </summary>
public class GitHubReleaseFile
{
    /// <summary>
    /// The file's name, such as "Nightclash-Launcher.exe".
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// Its SHA-256, as GitHub writes it: "sha256:" and the hex.
    /// </summary>
    public required string Digest { get; init; }
}
