using System.Text.Json;
using Nightclash.Launcher.Models;
using Nightclash.Launcher.Repositories;
using Nightclash.Mod.Models;
using Nightclash.Shared;
using Nightclash.Shared.Models;

namespace Nightclash.Launcher.Services;

/// <summary>
/// The player's saved loadouts, ready to show. One list for all of their characters, as in the game.
/// </summary>
public static class LoadoutService
{
    /// <summary>
    /// The saved loadouts by slot. Empty when there is none, null when the file cannot be read.
    /// </summary>
    public static List<SavedLoadout>? GetLoadouts()
    {
        try
        {
            return LoadoutRepository.GetLoadouts()
                .OrderBy(slot => slot.Key)
                .Select(slot => GetSavedLoadout(slot.Key, slot.Value))
                .ToList();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private static SavedLoadout GetSavedLoadout(int slot, Loadout loadout)
    {
        // The hand slots go left, right, left, right...
        List<LoadoutWeapon> weapons = loadout.Weapons.OrderBy(weapon => weapon.HandSlot).ToList();
        return new SavedLoadout
        {
            Slot = slot,
            Name = string.IsNullOrWhiteSpace(loadout.Name) ? LoadoutMenuText.DefaultName : loadout.Name.Trim(),
            LeftHand = weapons.Where(weapon => weapon.HandSlot % 2 == 0).Select(GetWeapon).ToList(),
            RightHand = weapons.Where(weapon => weapon.HandSlot % 2 == 1).Select(GetWeapon).ToList(),
            // The same item in two slots is one stack, saved twice.
            QuickItems = loadout.QuickItems.DistinctBy(item => item.ItemId).Select(GetQuickItem).ToList(),
        };
    }

    private static LoadoutItem GetWeapon(LoadoutWeapon weapon)
    {
        const uint UpgradeLevelSpan = 100; // a weapon id ends in its upgrade level

        ItemNames names = LoadoutRepository.GetItemNames();
        List<string> details = [];
        if (weapon.Skill != uint.MaxValue)
        {
            details.Add(GetName(names.Skills, weapon.Skill));
        }
        foreach (uint spell in new[] { weapon.Spell1, weapon.Spell2 }.Distinct())
        {
            if (spell != uint.MaxValue)
            {
                details.Add(GetName(names.Spells, spell));
            }
        }
        return new LoadoutItem
        {
            Name = GetName(names.Weapons, weapon.ItemId - weapon.ItemId % UpgradeLevelSpan),
            Detail = string.Join(" · ", details),
        };
    }

    private static LoadoutItem GetQuickItem(LoadoutQuickItem item)
    {
        const uint GoodsIdMask = 0x0FFFFFFF; // the first hex digit only says that it is a consumable

        return new LoadoutItem
        {
            Name = GetName(LoadoutRepository.GetItemNames().Goods, item.ItemId & GoodsIdMask),
            Detail = $"×{item.Quantity}",
        };
    }

    private static string GetName(SortedDictionary<uint, string> names, uint id)
    {
        return names.TryGetValue(id, out string? name) ? name : $"Unknown ({id})";
    }
}
