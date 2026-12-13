using System.Text;
using Nightclash.GameApi.Game;
using Nightclash.GameApi.Repositories;
using Nightclash.GameApi.Services;

namespace Nightclash.GameApi.Models;

/// <summary>
/// A player's data ("PlayerGameData"): name, level, weapons, inventory. Everything is live: each access asks the game again.
/// Another player's is a copy their game sends us, so it can only be read.
/// </summary>
public class PlayerData
{
    const int NameUnits = 16;

    internal PlayerData(nint address) => Address = address;

    internal nint Address { get; }

    /// <summary>
    /// The same player's data, and it was not loaded again in between.
    /// </summary>
    public bool IsSame(PlayerData other) => Address == other.Address;

    public uint Level => GameMemory.Read<uint>(Address + Offsets.PlayerGameData.Level);

    public uint MaxHealthPoints => GameMemory.Read<uint>(Address + Offsets.PlayerGameData.MaxHp);

    /// <summary>
    /// The id a placed map marker names its owner by.
    /// </summary>
    public uint MarkerOwnerId => GameMemory.Read<uint>(Address + Offsets.PlayerGameData.MapId);

    /// <summary>
    /// The name the player gave the character, exactly as typed (it can hold the '&lt;' and '&gt;' of the game's text markup).
    /// </summary>
    public string Name
    {
        get
        {
            var text = new StringBuilder(NameUnits);
            for (int unit = 0; unit < NameUnits; unit++)
            {
                char c = (char)GameMemory.Read<ushort>(Address + Offsets.PlayerGameData.Name + unit * 2);
                if (c == '\0')
                    break;
                text.Append(c);
            }
            return text.ToString();
        }
    }

    /// <summary>
    /// The weapons in the hands, empty hands left out.
    /// </summary>
    public List<HandWeapon> GetHandWeapons() => InventoryRepository.GetHandWeapons(Address);

    /// <summary>
    /// Every stack in the inventory.
    /// </summary>
    public List<InventoryItem> GetInventory() => InventoryRepository.GetInventory(Address);

    /// <summary>
    /// The items in the pouch, in pouch order, empty slots left out.
    /// </summary>
    public List<PouchItem> GetPouchItems() => InventoryRepository.GetPouchItems(Address);

    /// <summary>
    /// The hand weapons and the pouch goods, as a loadout keeps them.
    /// </summary>
    public SavedEquipment CaptureEquipment() => EquipmentService.Capture(Address);
}

/// <summary>
/// The local player's data, the only one that can be changed.
/// What is marked GAME THREAD calls the game's own functions: run it inside GameThreadService.Enqueue.
/// </summary>
public sealed class LocalPlayerData : PlayerData
{
    internal LocalPlayerData(nint address) : base(address) { }

    /// <summary>
    /// The rune count the HUD shows at the top right.
    /// </summary>
    public uint Runes
    {
        get => GameMemory.Read<uint>(Address + Offsets.PlayerGameData.Runes);
        set => GameMemory.Write(Address + Offsets.PlayerGameData.Runes, value);
    }

    /// <summary>
    /// GAME THREAD. Sets the level and everything that follows from it (max HP, FP, stamina). Nothing is refilled.
    /// </summary>
    public void SetLevel(int level) => PlayerRepository.SetLevel(Address, level);

    /// <summary>
    /// GAME THREAD. Swaps the hand weapons and the pouch goods for the requested ones. The flask stays.
    /// </summary>
    public void ApplyEquipment(SavedEquipment equipment) => EquipmentService.Apply(Address, equipment);

    /// <summary>
    /// GAME THREAD. Takes quantity off an inventory stack (its index in GetInventory); at zero the stack leaves the inventory.
    /// </summary>
    public void RemoveItem(int inventoryIndex, uint quantity)
    {
        InventoryRepository.EnsureGameFunctions();
        InventoryRepository.RemoveItem(Address, (uint)inventoryIndex, quantity);
    }

    /// <summary>
    /// GAME THREAD. Sends our equipment and level to the other games of the session. Nothing does it by itself: without this the
    /// others keep drawing our old weapons.
    /// </summary>
    public void SendToOtherPlayers() => PlayerRepository.SendPlayerData();
}
