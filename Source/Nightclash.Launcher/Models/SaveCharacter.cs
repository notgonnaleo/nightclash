namespace Nightclash.Launcher.Models;

/// <summary>
/// One character of a save file.
/// </summary>
public class SaveCharacter
{
    /// <summary>
    /// The save slot, 0 to 9, the same number the game and the mod use.
    /// </summary>
    public required int Slot { get; init; }

    /// <summary>
    /// The character's name.
    /// </summary>
    public required string Name { get; init; }
}
