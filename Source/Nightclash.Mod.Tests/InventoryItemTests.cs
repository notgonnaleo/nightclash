using Nightclash.GameApi.Models;

namespace Nightclash.Mod.Tests;

/// <summary>
/// The first hex digit of an item id says what it is: 0 = weapon, 2 = talisman, 4 = consumables and other goods.
/// </summary>
public class InventoryItemTests
{
    [Fact]
    public void WeaponIsOnlyAWeapon()
    {
        InventoryItem item = new InventoryItem { ItemId = 0x000F4240 };

        Assert.True(item.IsWeapon);
        Assert.False(item.IsTalisman);
        Assert.False(item.IsGoods);
    }

    [Fact]
    public void TalismanIsOnlyATalisman()
    {
        InventoryItem item = new InventoryItem { ItemId = 0x20000010 };

        Assert.True(item.IsTalisman);
        Assert.False(item.IsWeapon);
        Assert.False(item.IsGoods);
    }

    [Fact]
    public void ConsumableIsNotTheFlaskAndNotASystemItem()
    {
        InventoryItem item = new InventoryItem { ItemId = 0x40000000 + 300 };

        Assert.True(item.IsGoods);
        Assert.False(item.IsFlask);
        Assert.False(item.IsSystemGoods);
    }

    // The flask has one id per upgrade: 1000 to 1025.
    [Theory]
    [InlineData(1000)]
    [InlineData(1025)]
    public void FlaskIsTheFlask(uint flaskId)
    {
        InventoryItem item = new InventoryItem { ItemId = 0x40000000 + flaskId };

        Assert.True(item.IsFlask);
    }

    [Fact]
    public void RelicsAndKeysAreSystemItems()
    {
        InventoryItem item = new InventoryItem { ItemId = 0x40000000 + 10000 };

        Assert.True(item.IsSystemGoods);
    }
}
