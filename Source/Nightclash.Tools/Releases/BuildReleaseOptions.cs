namespace Nightclash.Tools.Releases;

/// <summary>
/// What a release is built from.
/// </summary>
public sealed class BuildReleaseOptions
{
    /// <summary>
    /// The version, such as "0.5.0" (stable) or "0.5.0-beta.1" (beta).
    /// </summary>
    public required string Version { get; init; }

    /// <summary>
    /// The address of our API that goes inside the mod.
    /// </summary>
    public required string? ApiUrl { get; init; }

    /// <summary>
    /// The unpacked game folder, for the game data.
    /// </summary>
    public required string UnpackedDirectory { get; init; }

    /// <summary>
    /// esdtool.exe, for the game data.
    /// </summary>
    public required string EsdToolPath { get; init; }

    /// <summary>
    /// The me3 install that goes in the zip.
    /// </summary>
    public required string Me3Directory { get; init; }
}
