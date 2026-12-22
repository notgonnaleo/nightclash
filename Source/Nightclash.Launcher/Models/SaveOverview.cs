namespace Nightclash.Launcher.Models;

/// <summary>
/// What the Saves page shows.
/// </summary>
public class SaveOverview
{
    /// <summary>
    /// The Steam account the saves belong to. Null when no account signed in to Steam on this PC.
    /// </summary>
    public SteamAccount? Account { get; init; }

    /// <summary>
    /// The characters of the mod's save, by slot.
    /// </summary>
    public IReadOnlyList<SaveCharacter> Characters { get; init; } = [];

    /// <summary>
    /// Why the characters cannot be shown, in words for the player. Null when all is well.
    /// </summary>
    public string? Problem { get; init; }

    /// <summary>
    /// True when the mod already has a save, even one that cannot be read.
    /// </summary>
    public bool HasSave { get; init; }

    /// <summary>
    /// True when the player has a save of the normal game on this PC.
    /// </summary>
    public bool HasSteamSave { get; init; }
}
