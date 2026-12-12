using System.Text.Json.Serialization;
using Nightclash.Shared;

namespace Nightclash.Mod.Models;

/// <summary>
/// One equipped weapon as the game rolled it: which hand slot, which weapon, and the rolled extras.
/// </summary>
/// <param name="HandSlot">0 to 5 = L1 R1 L2 R2 L3 R3.</param>
/// <param name="ItemId">The weapon id (EquipParamWeapon row).</param>
/// <param name="CustomWeaponRow">EquipParamCustomWeapon row, uint.MaxValue = none.</param>
/// <param name="Skill">SwordArtsParam row, uint.MaxValue = the weapon's default skill.</param>
/// <param name="Spell1">Magic row of a seal or staff, uint.MaxValue = the weapon's default spells. Missing in version 1 files (LoadoutRepository.ReadAll fixes those).</param>
/// <param name="Spell2">Second Magic row, same rules as Spell1.</param>
public readonly record struct SavedWeapon(uint HandSlot, uint ItemId, uint CustomWeaponRow, uint Skill, uint Spell1 = uint.MaxValue, uint Spell2 = uint.MaxValue);

/// <summary>
/// One quick item in the pouch: the item id (category 4 in the top 4 bits) and how many.
/// </summary>
public readonly record struct SavedQuickItem(uint ItemId, uint Quantity);

/// <summary>
/// The whole loadouts.json: a format version and the saved slots by slot number (1 to 10). Empty slots are left out.
/// </summary>
public sealed record LoadoutFile(int Version, Dictionary<int, SavedEquipment> Slots)
{
    /// <summary>
    /// 2 = weapons keep their spells. Version 1 files have no spell fields.
    /// </summary>
    public const int CurrentVersion = 2;
}

/// <summary>
/// What a loadout slot holds: the hand weapons and the pouch, in pouch order.
/// </summary>
public sealed record SavedEquipment(List<SavedWeapon> Weapons, List<SavedQuickItem> QuickItems)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Name { get; init; }

    public const int HandSlotCount = 6;
    public const int PouchSlotCount = 18;
    public const uint MaxQuantity = 999;
    const uint GoodsCategory = 4, TalismanCategory = 2;

    /// <summary>
    /// The empty hand and the "no item" markers, never saved.
    /// </summary>
    public static bool IsEmptyWeapon(uint itemId) => itemId is 0 or 110000 or uint.MaxValue;

    /// <summary>
    /// The starting flask (goods rows 1000 to 1025): it always stays in the pouch, a loadout never saves or removes it.
    /// </summary>
    public static bool IsFlask(uint itemId) => (itemId & 0x0FFFFFFF) is >= 1000 and <= 1025;

    public static bool IsGoods(uint itemId) => itemId >> 28 == GoodsCategory;

    public static bool IsTalisman(uint itemId) => itemId >> 28 == TalismanCategory;

    /// <summary>
    /// The game's own goods (relics, murk, keys: rows from 10000 on), never dropped or saved as loot.
    /// </summary>
    public static bool IsSystemGoods(uint itemId) => IsGoods(itemId) && (itemId & 0x0FFFFFFF) >= 10000;

    /// <summary>
    /// Throws when the loadout holds something the game would not accept, so a bad file never reaches the inventory.
    /// </summary>
    public void Validate()
    {
        if (Name is not null && (string.IsNullOrWhiteSpace(Name) || Name.Length > LoadoutMenuText.MaxNameLength ||
            Name.Any(character => char.IsControl(character) || character is '<' or '>')))
            throw new InvalidDataException("Invalid loadout name.");

        var usedHandSlots = new HashSet<uint>();
        foreach (SavedWeapon weapon in Weapons)
        {
            if (weapon.HandSlot >= HandSlotCount || IsEmptyWeapon(weapon.ItemId) || weapon.ItemId >> 28 != 0 || !usedHandSlots.Add(weapon.HandSlot))
                throw new InvalidDataException("Invalid or duplicate weapon slot.");
        }

        if (QuickItems.Count > PouchSlotCount)
            throw new InvalidDataException("Too many quick items.");

        // The same good may fill several pouch slots, but it is one stack: every entry of it holds the same quantity.
        var stackQuantities = new Dictionary<uint, uint>();
        foreach (SavedQuickItem item in QuickItems)
        {
            if (!IsGoods(item.ItemId) || item.Quantity is 0 or > MaxQuantity || IsFlask(item.ItemId) ||
                !stackQuantities.TryAdd(item.ItemId, item.Quantity) && stackQuantities[item.ItemId] != item.Quantity)
                throw new InvalidDataException("Invalid quick item.");
        }
    }

    /// <summary>
    /// One line for the log: each weapon with its extras, then the quick items. -1 = none / the game's default.
    /// </summary>
    public override string ToString() =>
        $"weapons [{string.Join(", ", Weapons.Select(w =>
            $"hand {w.HandSlot} item {w.ItemId} custom {(int)w.CustomWeaponRow} skill {(int)w.Skill} spells {(int)w.Spell1}/{(int)w.Spell2}"))}] " +
        $"quick items [{string.Join(", ", QuickItems.Select(i => $"{i.ItemId:X8} x{i.Quantity}"))}]";

    /// <summary>
    /// Same weapons (in any hand order) and the same pouch (in order).
    /// </summary>
    public bool SameAs(SavedEquipment other) =>
        Weapons.OrderBy(weapon => weapon.HandSlot).SequenceEqual(other.Weapons.OrderBy(weapon => weapon.HandSlot)) &&
        QuickItems.SequenceEqual(other.QuickItems);
}
