namespace Nightclash.GameApi.Models;

/// <summary>
/// One stack in the player's inventory.
/// (e.g The entire player inventory data)
/// </summary>
/// <param name="Handle">The game's id for this stack; hand slots and pouch slots point at it.</param>
/// <param name="ItemId">Category in the top 4 bits (0 = weapon, 4 = goods), the param row below.</param>
public readonly record struct InventoryItem(uint Handle, uint ItemId, uint Quantity);

/// <summary>
/// A weapon in one of the six hand slots, with what the game rolled for it.
/// (e.g Player equipped weapon.)
/// </summary>
/// <param name="HandSlot">0 to 5 = L1 R1 L2 R2 L3 R3. Tells us which hand the player has the weapon equipped</param>
/// <param name="InventoryIndex">What RemoveItem and EquipWeapon take.</param>
/// <param name="CustomWeaponRow">EquipParamCustomWeapon row, uint.MaxValue = none.</param>
/// <param name="Skill">SwordArtsParam row, uint.MaxValue = the weapon's default skill.</param>
/// <param name="Spell1">Magic row of a seal or staff, uint.MaxValue = the weapon's default spells.</param>
/// <param name="Spell2">Second Magic row, same rules as Spell1.</param>
public readonly record struct HandWeapon(int HandSlot, uint ItemId, uint Handle, uint InventoryIndex, uint CustomWeaponRow, uint Skill, uint Spell1, uint Spell2);

/// <summary>
/// An item sitting in one of the 18 pouch (quick item) slots.
/// (e.g Consumables, Throw items and so on..)
/// </summary>
/// <param name="PouchSlot">0 to 17 in pouch order.</param>
/// <param name="InventoryIndex">What RemoveItem takes.</param>
//public readonly record struct PouchItem(int PouchSlot, uint Handle, uint InventoryIndex, uint ItemId, uint Quantity);
