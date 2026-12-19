namespace Nightclash.GameApi.Models;

/// <summary>
/// One weapon of the game's catalog: its id and the name the game shows for it, in the game's language. Not a weapon anyone
/// holds (that is Weapon, in the Inventory).
/// </summary>
public class WeaponCatalogEntry
{
    /// <summary>
    /// The weapon at +0: the name is the same at every upgrade level. Its affinity is part of it (Dagger 1000000, Fire Dagger
    /// 1000500).
    /// </summary>
    public uint WeaponId { get; init; }

    /// <summary>
    /// The name the game shows for it ("Fire Dagger").
    /// </summary>
    public string Name { get; init; } = "";
}
