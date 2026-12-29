using Nightclash.Shared.Models;

namespace Nightclash.Server.Features.Releases;

/// <summary>
/// A releases row.
/// </summary>
public sealed class ReleaseData
{
    /// <summary>
    /// The mod or the launcher.
    /// </summary>
    public required ProductType ProductType { get; init; }

    /// <summary>
    /// The version, such as "0.4.7".
    /// </summary>
    public required string Version { get; init; }

    /// <summary>
    /// Stable or beta.
    /// </summary>
    public required ReleaseChannel Channel { get; init; }

    /// <summary>
    /// The day it came out.
    /// </summary>
    public required DateTime Published { get; init; }

    /// <summary>
    /// The patch notes.
    /// </summary>
    public required string Notes { get; init; }

    /// <summary>
    /// The zip's name for the player.
    /// </summary>
    public required string FileName { get; init; }

    /// <summary>
    /// The zip inside the blobs folder. Null when it is on GitHub, or when an old beta's zip was deleted.
    /// </summary>
    public string? FilePath { get; init; }

    /// <summary>
    /// The zip's address on GitHub. Null when we keep it.
    /// </summary>
    public string? Url { get; init; }

    /// <summary>
    /// The zip's SHA-256, in hex.
    /// </summary>
    public required string Sha256 { get; init; }

    /// <summary>
    /// The zip's size.
    /// </summary>
    public required long SizeBytes { get; init; }

    /// <summary>
    /// The version of Seamless Co-op the mod was tested with. Null for the launcher.
    /// </summary>
    public string? SeamlessCoopVersion { get; init; }

    /// <summary>
    /// The SHA-256 of that version's nrsc.dll, in hex. Null for the launcher.
    /// </summary>
    public string? SeamlessCoopSha256 { get; init; }
}
