namespace Nightclash.Mod.Models;

/// <summary>
/// A weapon saved in a loadout: which hand slot, which weapon and the extras it rolled.
/// </summary>
public record LoadoutWeapon
{
    /// <summary>
    /// Which hand slot, 0 to 5, same numbering as Weapon.HandSlot.
    /// </summary>
    public required uint HandSlot { get; init; }

    /// <summary>
    /// The weapon (its first hex digit is 0).
    /// </summary>
    public required uint ItemId { get; init; }

    /// <summary>
    /// The rolled version of the weapon (its random extras). uint.MaxValue = the plain weapon.
    /// </summary>
    public required uint CustomWeaponRow { get; init; }

    /// <summary>
    /// The weapon skill. uint.MaxValue = the weapon's normal skill.
    /// </summary>
    public required uint Skill { get; init; }

    /// <summary>
    /// For a seal or a staff: the first spell. uint.MaxValue = its normal spell. Files from before spells were saved
    /// (version 1) have none, so this starts as the normal spell.
    /// </summary>
    public uint Spell1 { get; init; } = uint.MaxValue;

    /// <summary>
    /// For a seal or a staff: the second spell, same rules as Spell1.
    /// </summary>
    public uint Spell2 { get; init; } = uint.MaxValue;
}
