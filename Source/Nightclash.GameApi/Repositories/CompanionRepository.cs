using Nightclash.GameApi.Game;
using Nightclash.GameApi.Models;

namespace Nightclash.GameApi.Repositories;

/// <summary>
/// Reads and changes the characters that belong to a player (MEMORY_MAP §39), whichever Nightfarer they come from. What only
/// one Nightfarer has (e.g. whether the Revenant's family is summoned) does not go here.
/// </summary>
public static class CompanionRepository
{
    /// <summary>
    /// The companions of a player. Empty when they have none or their data is still loading.
    /// </summary>
    public static List<Companion> GetCompanions(Player owner)
    {
        const int reservedGroups = 2; // the list starts with two groups that belong to no player
        const int groupSize = 10; // each player has a group of 10 slots

        var companions = new List<Companion>();
        if (owner.Stats == null)
        {
            return companions;
        }

        try
        {
            nint worldCharacterManager = GameMemory.Read<nint>(GameMemory.ExeBase + Offsets.Executable.WorldChrManSlot);
            if (worldCharacterManager == 0)
            {
                return companions;
            }

            uint capacity = GameMemory.Read<uint>(worldCharacterManager + Offsets.WorldCharacterManager.CompanionListCapacity);
            nint entries = GameMemory.Read<nint>(worldCharacterManager + Offsets.WorldCharacterManager.CompanionListEntries);
            byte ownerNumber = (byte)owner.Stats.MarkerOwnerId; // the game uses only this byte too
            int group = (ownerNumber + reservedGroups) * groupSize;
            if (entries == 0 || group + groupSize > capacity)
            {
                return companions;
            }

            for (int slot = 0; slot < groupSize; slot++)
            {
                nint address = GameMemory.Read<nint>(entries + (group + slot) * Offsets.WorldCharacterManager.PlayerListEntrySize);
                if (address != 0)
                {
                    companions.Add(GetCompanion(slot, address));
                }
            }
        }
        catch (InvalidOperationException)
        {
            // A companion left the game while we were reading it: the ones already read are still good.
        }
        return companions;
    }

    /// <summary>
    /// Sets the companion's team on this game only: it decides whether this game treats it as a friend or a rival. The game can
    /// create a companion again during a match, with its first team. False when the companion is no longer in the game.
    /// </summary>
    public static bool UpdateTeamType(Companion companion, TeamType team)
    {
        try
        {
            if (GameMemory.Read<ulong>(companion.Address + Offsets.Character.Handle) != companion.Handle)
            {
                return false;
            }

            GameMemory.Write(companion.Address + Offsets.Character.Team, team);
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    private static Companion GetCompanion(int slot, nint address)
    {
        nint modules = GameMemory.Read<nint>(address + Offsets.Character.Modules);
        nint characterDataModule = GameMemory.Read<nint>(modules + Offsets.CharacterModule.Data);

        return new Companion
        {
            Slot = slot,
            Address = address,
            Handle = GameMemory.Read<ulong>(address + Offsets.Character.Handle),
            Team = GameMemory.Read<TeamType>(address + Offsets.Character.Team),
            HealthPoints = GameMemory.Read<uint>(characterDataModule + Offsets.CharacterDataModule.Hp),
            MaxHealthPoints = GameMemory.Read<uint>(characterDataModule + Offsets.CharacterDataModule.MaxHp),
        };
    }
}
