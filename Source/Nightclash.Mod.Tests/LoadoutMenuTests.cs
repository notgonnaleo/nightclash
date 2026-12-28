using Nightclash.Mod.Models;
using Nightclash.Mod.Modules;
using Nightclash.Shared;
using Nightclash.Shared.Models;

namespace Nightclash.Mod.Tests;

/// <summary>
/// What the loadout menus say.
/// </summary>
public class LoadoutMenuTests
{
    [Fact]
    public void HeaderHasTheNameAndWhatTheLoadoutHolds()
    {
        Loadout loadout = GetLoadout(" Bow ", weapons: 1, quickItems: 2);

        LoadoutMenuHeader header = LoadoutModule.GetMenuHeader(loadout, isSelected: false);

        Assert.Equal("Bow", header.Title);
        Assert.Equal("1 weapon  ·  2 pouch slots", header.Summary);
        Assert.Equal("Selected  ·  1 weapon  ·  2 pouch slots", LoadoutModule.GetMenuHeader(loadout, isSelected: true).Summary);
    }

    [Fact]
    public void LoadoutWithoutANameHasTheDefaultOne()
    {
        Assert.Equal("Saved loadout", LoadoutModule.GetMenuHeader(GetLoadout(null, weapons: 2, quickItems: 1), isSelected: false).Title);
        Assert.Equal("1. Saved loadout", LoadoutModule.GetArenaChoiceText(slot: 0, GetLoadout(null, weapons: 1, quickItems: 0)));
    }

    [Fact]
    public void ReviewSaysWhatChanged()
    {
        Loadout saved = GetLoadout("Bow", weapons: 2, quickItems: 1);

        Assert.Equal("Weapons unchanged  ·  Pouch unchanged", LoadoutModule.GetReviewSummary(saved, GetLoadout("Bow", weapons: 2, quickItems: 1)));
        Assert.Equal("1 weapon slot changed  ·  Pouch unchanged", LoadoutModule.GetReviewSummary(saved, GetLoadout("Bow", weapons: 3, quickItems: 1)));
        Assert.Equal("2 weapon slots changed  ·  Pouch changed", LoadoutModule.GetReviewSummary(saved, GetLoadout("Bow", weapons: 0, quickItems: 2)));
    }

    [Fact]
    public void TableRowSaysTheChosenLoadout()
    {
        Assert.Equal("2. Bow", LoadoutModule.GetArenaChoiceText(slot: 1, GetLoadout("Bow", weapons: 1, quickItems: 0)));
        Assert.Equal("Starting weapons", LoadoutModule.GetArenaChoiceText(slot: -1, GetLoadout("Bow", weapons: 1, quickItems: 0)));
        Assert.Equal("Starting weapons", LoadoutModule.GetArenaChoiceText(slot: 1, loadout: null)); // the slot was deleted
    }

    [Fact]
    public void DeletedLoadoutIsNoLongerTheChosenOne()
    {
        Assert.Equal(-1, LoadoutModule.GetSlotAfterDelete(slot: 2, deletedSlot: 2));
        Assert.Equal(1, LoadoutModule.GetSlotAfterDelete(slot: 1, deletedSlot: 2));
    }

    [Fact]
    public void RowKeepsItsLengthWhateverTheName()
    {
        // The game reserves the row's text once, so a new text always takes the same room.
        string longest = new string('W', LoadoutMenuText.MaxNameLength);

        Assert.Equal(LoadoutMenuText.TableRowLength, LoadoutMenuText.TableRowLabel("1. Bow").Length);
        Assert.Equal(LoadoutMenuText.TableRowLength, LoadoutMenuText.TableRowLabel($"10. {longest}").Length);
        Assert.Equal($"Loadouts: 10. {longest}", LoadoutMenuText.TableRowLabel($"10. {longest}"));
        Assert.Equal(LoadoutMenuText.TableRowLength, LoadoutMenuText.TableRowLabel(new string('W', 100)).Length);

        Assert.Equal(LoadoutMenuText.SavedLabelLength, LoadoutMenuText.SavedLabel(1, "Bow").Length);
        Assert.Equal(LoadoutMenuText.SavedLabelLength, LoadoutMenuText.SavedLabel(10, longest, selected: true).Length);

        Assert.Equal(LoadoutMenuText.StartingWeaponsRowLength, LoadoutMenuText.StartingWeaponsLabel(selected: false).Length);
        Assert.Equal(LoadoutMenuText.StartingWeaponsRowLength, LoadoutMenuText.StartingWeaponsLabel(selected: true).Length);
    }

    [Fact]
    public void ToastSaysWhenTheNextMatchUsesTheLoadout()
    {
        Assert.Equal("Loadout created.", LoadoutModule.GetSelectedToast("Loadout created", hasMatchAhead: false));
        Assert.Equal("Loadout created: your match uses it.", LoadoutModule.GetSelectedToast("Loadout created", hasMatchAhead: true));
    }

    [Fact]
    public void BackupHasOnlyTheSlotsWithALoadout()
    {
        List<LoadoutSlot> saved = LoadoutBackupModule.GetSavedSlots([null, GetLoadout("Bow", weapons: 1, quickItems: 0), null]);

        LoadoutSlot slot = Assert.Single(saved);
        Assert.Equal(2, slot.Slot); // as in the menu, which starts at 1
        Assert.Equal("Bow", slot.Name);
        Assert.Contains("1000000", slot.Loadout.GetRawText()); // the weapon
    }

    private static Loadout GetLoadout(string? name, int weapons, int quickItems)
    {
        return new Loadout
        {
            Name = name,
            Weapons =
            [
                .. Enumerable.Range(0, weapons).Select(handSlot => new LoadoutWeapon
                {
                    HandSlot = (uint)handSlot,
                    ItemId = 1000000,
                    CustomWeaponRow = uint.MaxValue,
                    Skill = uint.MaxValue,
                })
            ],
            QuickItems = [.. Enumerable.Repeat(new LoadoutQuickItem { ItemId = 0x40000000 + 300, Quantity = 5 }, quickItems)],
        };
    }
}
