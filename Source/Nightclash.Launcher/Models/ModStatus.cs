namespace Nightclash.Launcher.Models;

/// <summary>
/// The state of the mod on this PC.
/// </summary>
public class ModStatus
{
    /// <summary>
    /// Ready to play, or what is missing.
    /// </summary>
    public required ModState State { get; init; }

    /// <summary>
    /// The mod's files that are gone, only when the state is FilesMissing.
    /// </summary>
    public IReadOnlyList<string> MissingFiles { get; init; } = [];
}
