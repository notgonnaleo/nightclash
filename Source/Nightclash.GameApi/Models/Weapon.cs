namespace Nightclash.GameApi.Models;

/// <summary>
/// A weapon the player holds in one of the six hand slots (three per hand), with the extras it rolled when it dropped.
/// </summary>
public class Weapon : InventoryItem
{
    /// <summary>
    /// Which hand slot: 0 = left 1st, 1 = right 1st, 2 = left 2nd, 3 = right 2nd, 4 = left 3rd, 5 = right 3rd.
    /// </summary>
    public int HandSlot { get; init; }

    /// <summary>
    /// The rolled version of this weapon (its random extras), as the game's EquipParamCustomWeapon table lists them.
    /// uint.MaxValue = the plain weapon.
    /// </summary>
    public uint CustomWeaponRow { get; init; }

    /// <summary>
    /// The weapon skill (the move on the skill button). uint.MaxValue = the weapon's normal skill.
    /// </summary>
    public uint Skill { get; init; }

    /// <summary>
    /// For a seal or a staff: the first spell it casts. uint.MaxValue = its normal spell.
    /// </summary>
    public uint Spell1 { get; init; }

    /// <summary>
    /// For a seal or a staff: the second spell. uint.MaxValue = its normal spell.
    /// </summary>
    public uint Spell2 { get; init; }
}
