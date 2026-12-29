using Nightclash.GameApi.Models;
using Nightclash.Mod.Models;
using Nightclash.Mod.Services;

namespace Nightclash.Mod.Tests;

public class LoadoutTests
{
    // Shared by the tests below.
    private const uint FirePot = 0x40000000 + 300;
    private const uint ThrowingKnife = 0x40000000 + 301;
    private const uint Flask = 0x40000000 + 1000;

    [Fact]
    public void ValidLoadoutIsAccepted()
    {
        Loadout loadout = new Loadout
        {
            Weapons = [GetWeapon(handSlot: 0), GetWeapon(handSlot: 1)],
            QuickItems = [GetQuickItem(FirePot, 5)],
        };

        Assert.True(LoadoutService.IsValid(loadout));
    }

    [Fact]
    public void TwoWeaponsInTheSameHandSlotAreRefused()
    {
        Loadout loadout = new Loadout
        {
            Weapons = [GetWeapon(handSlot: 0), GetWeapon(handSlot: 0)],
            QuickItems = [],
        };

        Assert.False(LoadoutService.IsValid(loadout));
    }

    [Fact]
    public void WeaponInAHandSlotThatDoesNotExistIsRefused()
    {
        // The six hand slots are 0 to 5.
        Loadout loadout = new Loadout
        {
            Weapons = [GetWeapon(handSlot: 6)],
            QuickItems = [],
        };

        Assert.False(LoadoutService.IsValid(loadout));
    }

    [Fact]
    public void EmptyHandIsNotAWeapon()
    {
        const uint Unarmed = 110000;

        Loadout loadout = new Loadout
        {
            Weapons = [GetWeapon(handSlot: 0) with { ItemId = Unarmed }],
            QuickItems = [],
        };

        Assert.False(LoadoutService.IsValid(loadout));
    }

    [Theory]
    [InlineData(18, true)]
    [InlineData(19, false)]
    public void LoadoutHasAtMostEighteenQuickItems(int count, bool isAccepted)
    {
        Loadout loadout = new Loadout
        {
            Weapons = [],
            QuickItems = [.. Enumerable.Repeat(GetQuickItem(FirePot, 5), count)],
        };

        Assert.Equal(isAccepted, LoadoutService.IsValid(loadout));
    }

    [Theory]
    [InlineData("Bow", true)]
    [InlineData("12345678901234567890123456789012", true)] // 32 letters, the most
    [InlineData("123456789012345678901234567890123", false)]
    [InlineData("   ", false)]
    [InlineData("<b>", false)] // the game's text markup
    public void OnlyANameThePlayerCanTypeIsAccepted(string name, bool isAccepted)
    {
        Loadout loadout = new Loadout { Name = name, Weapons = [], QuickItems = [] };

        Assert.Equal(isAccepted, LoadoutService.IsValid(loadout));
    }

    [Fact]
    public void FlaskAsAQuickItemIsRefused()
    {
        Loadout loadout = new Loadout
        {
            Weapons = [GetWeapon(handSlot: 0)],
            QuickItems = [GetQuickItem(Flask, 1)],
        };

        Assert.False(LoadoutService.IsValid(loadout));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1000)]
    public void QuantityTheGameDoesNotAllowIsRefused(uint quantity)
    {
        Loadout loadout = new Loadout
        {
            Weapons = [GetWeapon(handSlot: 0)],
            QuickItems = [GetQuickItem(FirePot, quantity)],
        };

        Assert.False(LoadoutService.IsValid(loadout));
    }

    [Fact]
    public void SameConsumableInTwoSlotsIsAccepted()
    {
        Loadout loadout = new Loadout
        {
            Weapons = [GetWeapon(handSlot: 0)],
            QuickItems = [GetQuickItem(FirePot, 5), GetQuickItem(FirePot, 5)],
        };

        Assert.True(LoadoutService.IsValid(loadout));
    }

    [Fact]
    public void SameConsumableWithTwoQuantitiesIsRefused()
    {
        // Two slots with the same consumable are one stack, so the quantity must be the same.
        Loadout loadout = new Loadout
        {
            Weapons = [GetWeapon(handSlot: 0)],
            QuickItems = [GetQuickItem(FirePot, 5), GetQuickItem(FirePot, 4)],
        };

        Assert.False(LoadoutService.IsValid(loadout));
    }

    [Fact]
    public void OrderOfTheWeaponsDoesNotChangeTheLoadout()
    {
        Loadout first = new Loadout
        {
            Weapons = [GetWeapon(handSlot: 0), GetWeapon(handSlot: 1)],
            QuickItems = [],
        };
        Loadout second = new Loadout
        {
            Weapons = [GetWeapon(handSlot: 1), GetWeapon(handSlot: 0)],
            QuickItems = [],
        };

        Assert.True(LoadoutService.IsSameLoadout(first, second));
    }

    [Fact]
    public void FlaskIsNotReadIntoTheLoadout()
    {
        Inventory inventory = new Inventory
        {
            PouchItems =
            [
                new PouchItem { ItemId = Flask, Quantity = 3 },
                new PouchItem { ItemId = ThrowingKnife, Quantity = 10 },
            ],
        };

        Loadout? loadout = LoadoutService.GetLoadout(inventory);

        Assert.NotNull(loadout);
        LoadoutQuickItem quickItem = Assert.Single(loadout.QuickItems);
        Assert.Equal(ThrowingKnife, quickItem.ItemId);
    }

    [Fact]
    public void InventoryInTheMiddleOfAChangeGivesNoLoadout()
    {
        // The game never holds more than 999 of an item: a higher number is an item halfway through a change.
        Inventory inventory = new Inventory
        {
            PouchItems = [new PouchItem { ItemId = FirePot, Quantity = 1000 }],
        };

        Assert.Null(LoadoutService.GetLoadout(inventory));
    }

    [Theory]
    [InlineData(17, true)]
    [InlineData(18, false)]
    public void FlaskKeepsItsPlaceInThePouch(int quickItems, bool fits)
    {
        // The knives leave with the old loadout, the flask stays.
        Inventory inventory = new Inventory
        {
            PouchItems = [new PouchItem { ItemId = Flask, Quantity = 3 }, new PouchItem { ItemId = ThrowingKnife, Quantity = 10 }],
        };
        Loadout loadout = new Loadout
        {
            Weapons = [],
            QuickItems = [.. Enumerable.Repeat(GetQuickItem(FirePot, 5), quickItems)],
        };

        Assert.Equal(fits, LoadoutService.FitsInPouch(loadout, inventory));
    }

    [Fact]
    public void NewLoadoutTakesTheOldWeaponsAndConsumablesAway()
    {
        Weapon weapon = new Weapon { InventoryIndex = 7, ItemId = 1000000, Quantity = 1 };
        PouchItem knives = new PouchItem { InventoryIndex = 3, ItemId = ThrowingKnife, Quantity = 10 };
        PouchItem sameKnives = new PouchItem { InventoryIndex = 3, ItemId = ThrowingKnife, Quantity = 10, PouchSlot = 1 };
        PouchItem flask = new PouchItem { InventoryIndex = 5, ItemId = Flask, Quantity = 3 };
        Inventory inventory = new Inventory { Weapons = [weapon], PouchItems = [knives, sameKnives, flask] };

        List<InventoryItem> replaced = LoadoutService.GetReplacedItems(inventory);

        Assert.Equal([3u, 7u], replaced.Select(item => item.InventoryIndex)); // the knives once, never the flask
    }

    private static LoadoutWeapon GetWeapon(uint handSlot)
    {
        return new LoadoutWeapon
        {
            HandSlot = handSlot,
            ItemId = 1000000,
            CustomWeaponRow = uint.MaxValue,
            Skill = uint.MaxValue,
        };
    }

    private static LoadoutQuickItem GetQuickItem(uint itemId, uint quantity)
    {
        return new LoadoutQuickItem { ItemId = itemId, Quantity = quantity };
    }
}
