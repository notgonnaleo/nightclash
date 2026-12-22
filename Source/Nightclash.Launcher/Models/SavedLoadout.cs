namespace Nightclash.Launcher.Models;

/// <summary>
/// One saved loadout as the Loadouts page shows it, with names instead of ids.
/// </summary>
public class SavedLoadout
{
    /// <summary>
    /// The slot, 1 to 10, as the game's menu numbers it.
    /// </summary>
    public required int Slot { get; init; }

    /// <summary>
    /// The name the player gave it, or the default one.
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// The weapons of the left hand, first to third.
    /// </summary>
    public required IReadOnlyList<LoadoutItem> LeftHand { get; init; }

    /// <summary>
    /// The weapons of the right hand, first to third.
    /// </summary>
    public required IReadOnlyList<LoadoutItem> RightHand { get; init; }

    /// <summary>
    /// The items of the quick-item slots. One that sits in several slots is here once.
    /// </summary>
    public required IReadOnlyList<LoadoutItem> QuickItems { get; init; }
}
