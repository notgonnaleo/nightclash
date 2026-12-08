using Nightclash.Mod.Game;
using Nightclash.Mod.Models;

namespace Nightclash.Mod.Repositories;

public static class PlayerRepository
{
    private const int MaxPlayerSlots = 6; // Today we rely on SeamlessCoop, and it's capped to 6 players, So we also work based on that.

    public static List<Player> GetPlayers(nint gameExe)
    {
        var players = new List<Player>();

        nint worldCharacterManager = GameMemory.Read<nint>(gameExe + Offsets.Executable.WorldChrManSlot);
        if(worldCharacterManager == 0) 
            return players; 

        // Capacity can read as a random huge number which would make the loop go through
        // Billions of loops, so we want to cap it to 16, but the true value is always 6. 
        var capacityGarbageGuard = MaxPlayerSlots + 10;

        uint capacity = GameMemory.Read<uint>(worldCharacterManager + Offsets.WorldCharacterManager.PlayerListCapacity);
        if(capacity == 0 || capacity > capacityGarbageGuard) 
            return players;

        nint entries = GameMemory.Read<nint>(worldCharacterManager + Offsets.WorldCharacterManager.PlayerListEntries);

        for (int slot = 0; slot < capacity; slot++)
        {
            nint address = GameMemory.Read<nint>(entries + slot * Offsets.WorldCharacterManager.PlayerListEntrySize);

            if(address == 0)
                continue;

            try
            {
                players.Add(GetPlayer(gameExe, slot, address));
            }
            catch (InvalidOperationException)
            {
                // This means that the player just VANISHED during a process that had to read the memory player list. 
                // So WHY would he go away? that's the question we might wanna answer for a bug. 
                // Accordingly to Claude who is reviewing what I'm writting, it says this is will never be a bug but loading behavior.
            }
        }

        return players;
    }

    public static Player GetPlayer(nint gameExe, int slot, nint address)
    {
        nint classTable = GameMemory.Read<nint>(address);
        
        if(classTable != gameExe + Offsets.Executable.PlayerClassTable)
            throw new InvalidOperationException($"slot {slot}: 0x{address:X} is not a player");

        nint modules = GameMemory.Read<nint>(address + Offsets.Character.Modules);
        nint characterDataModule = GameMemory.Read<nint>(modules);

        return new Player
        {
            Slot = slot,
            Address = address, 
            Handle = GameMemory.Read<ulong>(address + Offsets.Character.Handle),
            SessionId = GameMemory.Read<ulong>(address + Offsets.Character.SessionId),
            CharacterTypeId = GameMemory.Read<int>(address + Offsets.Character.Type),
            TeamId = GameMemory.Read<byte>(address + Offsets.Character.Team),
            HealthPoints = GameMemory.Read<uint>(characterDataModule + Offsets.CharacterDataModule.Hp),
            MaxHealthPoints = GameMemory.Read<uint>(characterDataModule + Offsets.CharacterDataModule.MaxHp),
        };
    }
    
}