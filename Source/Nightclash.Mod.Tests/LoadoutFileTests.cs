using System.Text.Json;
using Nightclash.Mod.Models;
using Nightclash.Mod.Repositories;

namespace Nightclash.Mod.Tests;

/// <summary>
/// Each test has a folder of its own, deleted at the end: the player's real loadouts.json is never touched.
/// </summary>
public sealed class LoadoutFileTests : IDisposable
{
    private const int SlotCount = 10;

    private readonly string folder = Directory.CreateTempSubdirectory("nightclash-tests-").FullName;

    private string FilePath => Path.Combine(folder, "loadouts.json");

    public void Dispose()
    {
        Directory.Delete(folder, true);
    }

    [Fact]
    public void SavedLoadoutsAreReadBackInTheSameSlots()
    {
        Loadout?[] slots = new Loadout?[SlotCount];
        slots[2] = new Loadout
        {
            Name = "Bow",
            Weapons = [new LoadoutWeapon { HandSlot = 1, ItemId = 1000000, CustomWeaponRow = 7, Skill = 8, Spell1 = 9, Spell2 = 10 }],
            QuickItems = [new LoadoutQuickItem { ItemId = 0x4000012C, Quantity = 5 }],
        };

        LoadoutRepository.WriteAll(slots, FilePath);
        Loadout?[] read = LoadoutRepository.ReadAll(SlotCount, FilePath);

        Loadout loadout = Assert.Single(read.OfType<Loadout>());
        Assert.Same(loadout, read[2]);
        Assert.Equal("Bow", loadout.Name);
        Assert.Equal(slots[2]!.Weapons, loadout.Weapons);
        Assert.Equal(slots[2]!.QuickItems, loadout.QuickItems);
        Assert.Equal([FilePath], Directory.GetFiles(folder)); // no temporary file is left
    }

    [Fact]
    public void MissingFileMeansEmptySlots()
    {
        Assert.All(LoadoutRepository.ReadAll(SlotCount, FilePath), Assert.Null);
        Assert.All(LoadoutRepository.ReadAll(SlotCount, Path.Combine(folder, "missing", "loadouts.json")), Assert.Null);
    }

    [Fact]
    public void VersionOneFileGetsTheDefaultSpells()
    {
        WriteFile(version: 1, slot: 1, quantity: 5);

        Loadout? loadout = LoadoutRepository.ReadAll(SlotCount, FilePath)[0];

        Assert.NotNull(loadout);
        LoadoutWeapon weapon = Assert.Single(loadout.Weapons);
        Assert.Equal(uint.MaxValue, weapon.Spell1);
        Assert.Equal(uint.MaxValue, weapon.Spell2);
    }

    [Theory]
    [InlineData(3, 1, 5)] // a version that does not exist
    [InlineData(2, 0, 5)] // the slots are 1 to 10
    [InlineData(2, 11, 5)]
    [InlineData(2, 1, 1000)] // the game holds at most 999 of an item
    public void FileWithAnInvalidLoadoutIsRefused(int version, int slot, int quantity)
    {
        WriteFile(version, slot, quantity);

        Assert.Throws<InvalidDataException>(() => LoadoutRepository.ReadAll(SlotCount, FilePath));
    }

    [Fact]
    public void BrokenFileIsRefused()
    {
        File.WriteAllText(FilePath, "{ \"version\": 2, ");
        Assert.Throws<JsonException>(() => LoadoutRepository.ReadAll(SlotCount, FilePath));

        File.WriteAllText(FilePath, "null");
        Assert.Throws<InvalidDataException>(() => LoadoutRepository.ReadAll(SlotCount, FilePath));

        File.WriteAllText(FilePath, new string(' ', 200 * 1024));
        Assert.Throws<InvalidDataException>(() => LoadoutRepository.ReadAll(SlotCount, FilePath));
    }

    [Fact]
    public void InvalidLoadoutIsNotSaved()
    {
        Loadout invalid = new Loadout { Weapons = [], QuickItems = [new LoadoutQuickItem { ItemId = 0x4000012C, Quantity = 0 }] };

        Assert.Throws<InvalidDataException>(() => LoadoutRepository.WriteAll([invalid], FilePath));
        Assert.False(File.Exists(FilePath));
    }

    /// <summary>
    /// A file with one weapon without spells, as version 1 wrote it, and one consumable.
    /// </summary>
    private void WriteFile(int version, int slot, int quantity)
    {
        File.WriteAllText(FilePath, $$"""
            {
              "version": {{version}},
              "slots": {
                "{{slot}}": {
                  "weapons": [{ "handSlot": 0, "itemId": 1000000, "customWeaponRow": 4294967295, "skill": 4294967295 }],
                  "quickItems": [{ "itemId": 1073742124, "quantity": {{quantity}} }]
                }
              }
            }
            """);
    }
}
