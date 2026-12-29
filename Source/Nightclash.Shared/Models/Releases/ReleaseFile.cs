namespace Nightclash.Shared.Models;

/// <summary>
/// The file of a release: the mod's zip or the launcher's exe.
/// </summary>
public class ReleaseFile
{
    /// <summary>
    /// The file's name, such as "Nightclash.zip".
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// The SHA-256 the downloaded file must have, in hex.
    /// </summary>
    public required string Sha256 { get; init; }

    /// <summary>
    /// The size in bytes.
    /// </summary>
    public required long Size { get; init; }

    /// <summary>
    /// Where to download it: a full address, or a route of our API when the server keeps the file. Null in a release.json: the
    /// file is next to it.
    /// </summary>
    public string? Url { get; init; }
}
