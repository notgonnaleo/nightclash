using Nightclash.GameApi.Models;
using Nightclash.Mod.Modules;

namespace Nightclash.Mod.Tests;

/// <summary>
/// What a player drops when a rival kills them in a Battle Royale. Item ids: the first hex digit is the type (0 weapon,
/// 2 talisman, 4 consumables and other goods).
/// </summary>
public class DeathDropTests
{
    private const uint Sword = 1000000;
    private const uint Talisman = 0x20000000;
    private const uint Goods = 0x40000000;
    private const uint FirePot = Goods + 300;
    private const uint Flask = Goods + 1000;
    private const uint Relic = Goods + 10000;

    [Theory]
    [InlineData(0)]
    [InlineData(30)]
    public void DeathSoonAfterARivalsHitDropsTheEquipment(double secondsSinceRivalHit)
    {
        Assert.True(BattleRoyaleLootModule.IsKilledByRival(secondsSinceRivalHit));

        Inventory inventory = new Inventory
        {
            Weapons = [new Weapon { ItemId = Sword, Quantity = 1 }],
            Items = [new InventoryItem { ItemId = Talisman, Handle = 5, Quantity = 1 }],
            PouchItems = [new PouchItem { ItemId = FirePot, Handle = 6, Quantity = 4 }],
        };

        var drop = BattleRoyaleLootModule.GetDroppedItems(inventory);

        Assert.Equal([(Sword, (ushort)1), (Talisman, (ushort)1), (FirePot, (ushort)4)], drop.Items);
        Assert.Equal([(Talisman, 5u)], drop.Talismans);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(30.1)]
    public void DeathWithoutARecentRivalHitDropsNothing(double? secondsSinceRivalHit)
    {
        Assert.False(BattleRoyaleLootModule.IsKilledByRival(secondsSinceRivalHit));
    }

    [Fact]
    public void FlaskAndSystemGoodsNeverDrop()
    {
        Inventory inventory = new Inventory
        {
            PouchItems =
            [
                new PouchItem { ItemId = Flask, Handle = 1, Quantity = 3 },
                new PouchItem { ItemId = Relic, Handle = 2, Quantity = 1 },
            ],
        };

        Assert.Empty(BattleRoyaleLootModule.GetDroppedItems(inventory).Items);
    }

    [Fact]
    public void StackInTwoQuickItemSlotsDropsOnce()
    {
        // The same handle in two slots is one stack.
        Inventory inventory = new Inventory
        {
            PouchItems =
            [
                new PouchItem { ItemId = FirePot, Handle = 1, Quantity = 4, PouchSlot = 0 },
                new PouchItem { ItemId = FirePot, Handle = 1, Quantity = 4, PouchSlot = 1 },
            ],
        };

        Assert.Equal([(FirePot, (ushort)4)], BattleRoyaleLootModule.GetDroppedItems(inventory).Items);
    }

    [Fact]
    public void AtMostFiveTalismansAndTenConsumablesDrop()
    {
        Inventory inventory = new Inventory
        {
            Items = [.. Enumerable.Range(1, 8).Select(number => new InventoryItem { ItemId = Talisman, Handle = (uint)number, Quantity = 1 })],
            PouchItems = [.. Enumerable.Range(1, 18).Select(number => new PouchItem { ItemId = FirePot, Handle = (uint)number, Quantity = 1 })],
        };

        var drop = BattleRoyaleLootModule.GetDroppedItems(inventory);

        Assert.Equal(5, drop.Items.Count(item => item.ItemId == Talisman));
        Assert.Equal(5, drop.Talismans.Count);
        Assert.Equal(10, drop.Items.Count(item => item.ItemId == FirePot));
    }
}
