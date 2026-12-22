namespace Nightclash.GameApi.Models;

/// <summary>
/// Everything the player carries, plus what is in the hands and in the quick-item slots right now.
/// </summary>
public class Inventory
{
    /// <summary>
    /// Everything the player carries (weapons, consumables, talismans, key items), one entry per stack.
    /// </summary>
    public List<InventoryItem> Items { get; init; } = [];

    /// <summary>
    /// The weapons in the hands right now; empty hands are left out.
    /// </summary>
    public List<Weapon> Weapons { get; init; } = [];

    /// <summary>
    /// What is in the quick-item slots right now, in slot order; empty slots are left out.
    /// </summary>
    public List<PouchItem> PouchItems { get; init; } = [];
}
