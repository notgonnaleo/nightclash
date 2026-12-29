namespace Nightclash.Shared.Models;

/// <summary>
/// The Seamless Co-op a release was built and tested with.
/// </summary>
public class ReleaseSeamlessCoop
{
    /// <summary>
    /// Its version, such as "1.1.3".
    /// </summary>
    public required string Version { get; init; }

    /// <summary>
    /// The SHA-256 of that version's nrsc.dll, in hex.
    /// </summary>
    public required string NrscSha256 { get; init; }
}
