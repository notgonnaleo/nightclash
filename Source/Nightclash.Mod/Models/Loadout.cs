using System.Text.Json.Serialization;

namespace Nightclash.Mod.Models;

/// <summary>
/// One saved loadout (a slot in loadouts.json): the weapons in the hands and the items in the quick-item slots.
/// </summary>
public class Loadout
{
    /// <summary>
    /// The name the player typed for this loadout; null = the default name.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Name { get; init; }

    /// <summary>
    /// The weapons in the hands, one per hand slot.
    /// </summary>
    public required List<LoadoutWeapon> Weapons { get; init; }

    /// <summary>
    /// What sits in the quick-item slots, in slot order. The flask is never saved: it always stays.
    /// </summary>
    public required List<LoadoutQuickItem> QuickItems { get; init; }
}
