namespace Nightclash.Tools.Releases;

/// <summary>
/// A release of our GitHub repository.
/// </summary>
public class GitHubRelease
{
    /// <summary>
    /// Its git tag, such as "v0.4.7".
    /// </summary>
    public required string TagName { get; init; }

    /// <summary>
    /// True while only we see it.
    /// </summary>
    public required bool IsDraft { get; init; }

    /// <summary>
    /// The commit or branch the tag was made from.
    /// </summary>
    public required string TargetCommitish { get; init; }

    /// <summary>
    /// The files players download.
    /// </summary>
    public required List<GitHubReleaseFile> Assets { get; init; }
}
