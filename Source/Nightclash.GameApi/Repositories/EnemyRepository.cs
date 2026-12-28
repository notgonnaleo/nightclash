using System.Numerics;
using Nightclash.GameApi.Game;
using Nightclash.GameApi.Models;

namespace Nightclash.GameApi.Repositories;

/// <summary>
/// The enemies the game has loaded around this game's own player, some hundred metres far (MEMORY_MAP §15).
/// </summary>
public static class EnemyRepository
{
    /// <summary>
    /// Every living common enemy (TeamType.Enemy), no boss. Reads a lot of memory: not for every tick.
    /// </summary>
    public static List<Character> GetLivingEnemies()
    {
        const int MostCharacters = 2500; // enough for the island, and a limit when a list reads as garbage

        var enemies = new List<Character>();
        nint worldCharacterManager = GameMemory.Read<nint>(GameMemory.ExeBase + Offsets.Executable.WorldChrManSlot);
        if (worldCharacterManager == 0)
        {
            return enemies;
        }

        nint localPlayer = GameMemory.Read<nint>(worldCharacterManager + Offsets.WorldCharacterManager.LocalPlayer);
        if (localPlayer == 0)
        {
            return enemies;
        }

        Vector3 gridOrigin = GameMemory.Read<Vector3>(localPlayer + Offsets.Character.GridOrigin);
        int seen = 0;
        for (int index = 0; index < Offsets.WorldCharacterManager.CharacterListCount; index++)
        {
            nint list = GameMemory.Read<nint>(worldCharacterManager + Offsets.WorldCharacterManager.CharacterLists + index * sizeof(long));
            foreach (nint address in GetCharacterAddresses(list))
            {
                seen++;
                if (seen > MostCharacters)
                {
                    return enemies;
                }

                Character? enemy = GetLivingEnemy(address, gridOrigin);
                if (enemy != null)
                {
                    enemies.Add(enemy);
                }
            }
        }
        return enemies;
    }

    private static List<nint> GetCharacterAddresses(nint list)
    {
        const uint MostPlaces = 0x2000; // more than this is no list

        var addresses = new List<nint>();
        if (list == 0)
        {
            return addresses;
        }

        try
        {
            uint capacity = GameMemory.Read<uint>(list + Offsets.CharacterList.Capacity);
            nint entries = GameMemory.Read<nint>(list + Offsets.CharacterList.Entries);
            if (entries == 0 || capacity > MostPlaces)
            {
                return addresses;
            }

            // The whole list at once: most places of the lists are empty, and one read each takes long.
            var bytes = new byte[capacity * Offsets.WorldCharacterManager.PlayerListEntrySize];
            if (!GameMemory.TryReadBytes(entries, bytes))
            {
                return addresses;
            }

            for (int place = 0; place < capacity; place++)
            {
                nint address = (nint)BitConverter.ToInt64(bytes, place * Offsets.WorldCharacterManager.PlayerListEntrySize);
                if (address != 0)
                {
                    addresses.Add(address);
                }
            }
        }
        catch (InvalidOperationException)
        {
            // The list went away with its part of the map while we were reading it.
        }
        return addresses;
    }

    /// <summary>
    /// Null for anything that is not a living common enemy.
    /// </summary>
    private static Character? GetLivingEnemy(nint address, Vector3 gridOrigin)
    {
        try
        {
            TeamType team = GameMemory.Read<TeamType>(address + Offsets.Character.Team);
            if (team != TeamType.Enemy)
            {
                return null;
            }

            nint modules = GameMemory.Read<nint>(address + Offsets.Character.Modules);
            nint data = GameMemory.Read<nint>(modules + Offsets.CharacterModule.Data);
            nint physics = GameMemory.Read<nint>(modules + Offsets.CharacterModule.Physics);
            uint healthPoints = GameMemory.Read<uint>(data + Offsets.CharacterDataModule.Hp);
            if (healthPoints == 0 || GameMemory.Read<nint>(physics) != GameMemory.ExeBase + Offsets.Executable.PhysicsModuleClassTable)
            {
                return null;
            }

            return new Character
            {
                Address = address,
                Handle = GameMemory.Read<ulong>(address + Offsets.Character.Handle),
                Team = team,
                HealthPoints = healthPoints,
                MaxHealthPoints = GameMemory.Read<uint>(data + Offsets.CharacterDataModule.MaxHp),
                Position = GameMemory.Read<Vector3>(physics + Offsets.CharacterPhysicsModule.Position) - gridOrigin,
            };
        }
        catch (InvalidOperationException)
        {
            return null; // it left the game while we were reading it
        }
    }
}
