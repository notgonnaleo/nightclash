using System.Numerics;
using Nightclash.Mod.Game;
using Nightclash.Mod.Models;

namespace Nightclash.Mod.Repositories;

public static class PlayerRepository
{
    private const int MaxPlayerSlots = 6; // Today we rely on SeamlessCoop, and it's capped to 6 players, So we also work based on that.

    public static List<Player> GetPlayers(nint exeBase, ulong localSteamId)
    {
        var players = new List<Player>();

        nint worldCharacterManager = GameMemory.Read<nint>(exeBase + Offsets.Executable.WorldChrManSlot);
        if(worldCharacterManager == 0) 
            return players; 

        // Player capacity can read as a random huge number which would make the loop go through
        // Billions of loops, so we want to cap it to 16, but the true value is always 6. 
        var capacityGarbageGuard = MaxPlayerSlots + 10;

        uint capacity = GameMemory.Read<uint>(worldCharacterManager + Offsets.WorldCharacterManager.PlayerListCapacity);
        if(capacity == 0 || capacity > capacityGarbageGuard) 
            return players;

        nint entries = GameMemory.Read<nint>(worldCharacterManager + Offsets.WorldCharacterManager.PlayerListEntries);

        // Get the memory address for the local player (the first player in the list). 
        nint localPlayerAddress = GameMemory.Read<nint>(entries);
        if (localPlayerAddress == 0)
            return players; // Means that we are not at a map yet. (Loading screen possible?)

        // Now we get the actual player position.
        Vector3 gridOrigin = GameMemory.Read<Vector3>(localPlayerAddress + Offsets.Character.GridOrigin);

        for (int slot = 0; slot < capacity; slot++)
        {
            nint address = GameMemory.Read<nint>(entries + slot * Offsets.WorldCharacterManager.PlayerListEntrySize);

            if(address == 0)
                continue;

            try
            {
                players.Add(GetPlayer(exeBase, slot, address, gridOrigin, localSteamId));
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

    public static Player GetPlayer(nint exeBase, int slot, nint address, Vector3 gridOrigin, ulong localSteamId)
    {
        nint classTable = GameMemory.Read<nint>(address);
        
        if(classTable != exeBase + Offsets.Executable.PlayerClassTable)
            throw new InvalidOperationException($"slot {slot}: 0x{address:X} is not a player");

        nint modules = GameMemory.Read<nint>(address + Offsets.Character.Modules);
        nint physicsModule = GameMemory.Read<nint>(modules + Offsets.CharacterModule.Physics);
        nint characterDataModule = GameMemory.Read<nint>(modules);

        // Picks the parent (Character's Session), We do this to grab the Steam ID with the data provided by the 
        // game own network and character memory addresses
        nint session = GameMemory.Read<nint>(address + Offsets.Character.Session);
        
        ulong gameSessionSteamId = 0;
        if(session != 0)
            gameSessionSteamId = GameMemory.Read<ulong>(session + Offsets.CharacterSession.SteamId);

        // The game data only fills the local player Steam ID once we are at an expedition, during the Roundtable it's zero.
        // Since the Steam API knows only our own local account we fill that gap at the start of the game.
        // FYI: Other players (where Slot is not position zero) can still have Steam ID zero which means unknown player.
        ulong steamId = gameSessionSteamId;
        if (steamId == 0 && slot == 0) // This means that everytime the local player Steam ID is zero we will fetch Steam API
            steamId = localSteamId;

        return new Player
        {
            Slot = slot,
            Address = address, 
            Handle = GameMemory.Read<ulong>(address + Offsets.Character.Handle),
            SessionId = GameMemory.Read<ulong>(address + Offsets.Character.SessionId),
            MapId = GameMemory.Read<uint>(address + Offsets.Character.MapId),
            CharacterTypeId = GameMemory.Read<int>(address + Offsets.Character.Type),
            Team = GameMemory.Read<TeamType>(address + Offsets.Character.Team),
            HealthPoints = GameMemory.Read<uint>(characterDataModule + Offsets.CharacterDataModule.Hp),
            MaxHealthPoints = GameMemory.Read<uint>(characterDataModule + Offsets.CharacterDataModule.MaxHp),

            // Player position is tricky, the game has some sort of grid around the player which everytime the player 
            // Goes closer to the end of the grid, the grid resets it's start position closer to the player.
            // So the the way we actually get the X,Y,Z for the player position is by accessing the game physics memory combined with the position offset and subtracting the value by the current grid origin position.
            Position = GameMemory.Read<Vector3>(physicsModule + Offsets.CharacterPhysicsModule.Position) - gridOrigin,
            SteamId = steamId,
            CombatState = GameMemory.Read<byte>(address + Offsets.Character.CombatState),
        };
    }

    public static void SetTeam(nint exeBase, Player player, TeamType team)
    {
        nint classTable = GameMemory.Read<nint>(player.Address);
        if (classTable != exeBase + Offsets.Executable.PlayerClassTable)
            throw new InvalidOperationException($"slot {player.Slot}: 0x{player.Address:X} is no longer a player, team not written");

        GameMemory.Write(player.Address + Offsets.Character.Team, team);
    }

    /// <summary>
    /// Moves the local player to a world position, facing a heading (degrees; in this game +90 faces -x).
    /// Only the local player: other players' positions come from the network and would be overwritten.
    /// The game can undo a move (TRAPS), so read the position back before trusting it. No heading = the player keeps theirs.
    /// </summary>
    public static void SetLocalPosition(nint exeBase, Player local, Vector3 worldPosition, float? yawDegrees)
    {
        nint physicsModule = LocalPhysicsModule(exeBase, local);

        // The reverse of GetPlayer: the physics position is the world position plus the grid origin.
        Vector3 gridOrigin = GameMemory.Read<Vector3>(local.Address + Offsets.Character.GridOrigin);
        GameMemory.Write(physicsModule + Offsets.CharacterPhysicsModule.Position, worldPosition + gridOrigin);

        if (yawDegrees is { } yaw)
            WriteYaw(physicsModule, yaw);
    }

    /// <summary>Turns the local player to a heading (degrees, as in SetLocalPosition) without moving them.</summary>
    public static void SetLocalYaw(nint exeBase, Player local, float yawDegrees) =>
        WriteYaw(LocalPhysicsModule(exeBase, local), yawDegrees);

    /// <summary>A rotation of yaw degrees about the y axis.</summary>
    static void WriteYaw(nint physicsModule, float yawDegrees)
    {
        float half = yawDegrees * MathF.PI / 360f;
        GameMemory.Write(physicsModule + Offsets.CharacterPhysicsModule.Orientation, new Quaternion(0f, MathF.Sin(half), 0f, MathF.Cos(half)));
    }

    /// <summary>The local player's physics module, checked before anything is written to it.</summary>
    static nint LocalPhysicsModule(nint exeBase, Player local)
    {
        if (!local.IsLocalPlayer)
            throw new InvalidOperationException($"slot {local.Slot} is not the local player, position not written");

        if (GameMemory.Read<nint>(local.Address) != exeBase + Offsets.Executable.PlayerClassTable)
            throw new InvalidOperationException($"0x{local.Address:X} is no longer a player, position not written");

        nint modules = GameMemory.Read<nint>(local.Address + Offsets.Character.Modules);
        nint physicsModule = GameMemory.Read<nint>(modules + Offsets.CharacterModule.Physics);
        if (GameMemory.Read<nint>(physicsModule) != exeBase + Offsets.Executable.PhysicsModuleClassTable)
            throw new InvalidOperationException("physics module layout does not match, position not written");

        return physicsModule;
    }

    /// <summary>
    /// First bytes of SendPlayerData on game 1.03.3 (mov [rsp+8],rbx; push rdi; sub rsp,0x240): a patched game would move it.
    /// </summary>
    static readonly byte[] SendPlayerDataSignature = [0x48, 0x89, 0x5C, 0x24, 0x08, 0x57, 0x48, 0x81, 0xEC, 0x40, 0x02, 0x00];

    /// <summary>
    /// GAME THREAD. Sets the local player's level and everything that follows from it: the game's SetLevel writes the level
    /// and the attributes but not the max HP / FP / stamina, so the game's own stat recalculation runs after it; the "level
    /// reached" is written too, or weapon skills that need a level stay locked. Current HP / FP are not refilled.
    /// </summary>
    public static unsafe void SetLevel(nint exeBase, nint gameData, int level)
    {
        var setLevel = (delegate* unmanaged<nint, int, ulong>)(exeBase + Offsets.GameFunctions.SetLevel);
        var recalculateStats = (delegate* unmanaged<nint, ulong>)(exeBase + Offsets.GameFunctions.RecalculateStats);

        setLevel(gameData, level);
        GameMemory.Write(gameData + Offsets.PlayerGameData.LevelReached, level);
        recalculateStats(gameData);
    }

    /// <summary>
    /// GAME THREAD. Sends the local player's data (equipment, level) to the other games of the session. Our add and equip
    /// calls never send it, so without this the other players keep drawing our old weapons. Does nothing outside a session.
    /// </summary>
    public static unsafe void SendPlayerData(nint exeBase)
    {
        for (int index = 0; index < SendPlayerDataSignature.Length; index++)
            if (GameMemory.Read<byte>(exeBase + Offsets.GameFunctions.SendPlayerData + index) != SendPlayerDataSignature[index])
                throw new InvalidOperationException("SendPlayerData signature does not match this game build");

        var sendPlayerData = (delegate* unmanaged<byte>)(exeBase + Offsets.GameFunctions.SendPlayerData);
        sendPlayerData();
    }

    /// <summary>
    /// Writes the local player's current HP (the character data module's field, what the HP bar and the hits use).
    /// </summary>
    public static void SetLocalHp(Player local, uint hp)
    {
        if (!local.IsLocalPlayer)
            throw new InvalidOperationException("only the local player's HP is written");

        nint characterDataModule = GameMemory.Read<nint>(GameMemory.Read<nint>(local.Address + Offsets.Character.Modules) + Offsets.CharacterModule.Data);
        GameMemory.Write(characterDataModule + Offsets.CharacterDataModule.Hp, hp);
    }

    /// <summary>
    /// A charge needed above this is not a real gauge (a guard before any write).
    /// </summary>
    const float MaxUltimateNeeded = 1.0e6f;

    /// <summary>
    /// The player's ultimate art charge now and the charge a full gauge holds; false when it does not read as a real gauge.
    /// </summary>
    public static bool TryGetUltimate(Player player, out nint gauges, out float charge, out float needed)
    {
        gauges = GameMemory.Read<nint>(GameMemory.Read<nint>(player.Address + Offsets.Character.Modules) + Offsets.CharacterModule.Gauges);
        charge = needed = 0;
        if (gauges == 0)
            return false;

        charge = GameMemory.Read<float>(gauges + Offsets.CharacterGauges.UltimateCharge);
        needed = GameMemory.Read<float>(gauges + Offsets.CharacterGauges.UltimateNeeded);
        return float.IsFinite(needed) && needed > 0 && needed <= MaxUltimateNeeded &&
               float.IsFinite(charge) && charge >= 0 && charge <= needed;
    }

    /// <summary>
    /// Sets the local player's ultimate art charge (the gauge address from TryGetUltimate).
    /// </summary>
    public static void SetUltimateCharge(nint gauges, float charge) =>
        GameMemory.Write(gauges + Offsets.CharacterGauges.UltimateCharge, charge);

    /// <summary>
    /// The player's PlayerGameData (weapons, inventory, pouch). Checks the physics module's class first,
    /// so a player that is being unloaded is never mistaken for a live one.
    /// </summary>
    public static nint GetGameData(nint exeBase, Player player)
    {
        nint modules = GameMemory.Read<nint>(player.Address + Offsets.Character.Modules);
        nint physicsModule = GameMemory.Read<nint>(modules + Offsets.CharacterModule.Physics);
        if (GameMemory.Read<nint>(physicsModule) != exeBase + Offsets.Executable.PhysicsModuleClassTable)
            throw new InvalidOperationException($"slot {player.Slot}: physics module layout does not match");

        nint gameData = GameMemory.Read<nint>(player.Address + Offsets.Character.GameData);
        if (gameData == 0)
            throw new InvalidOperationException($"slot {player.Slot}: player data unavailable");

        return gameData;
    }

    /// <summary>
    /// The map id and the tile-local position the game keeps for a character (what an item drop uses; MEMORY_MAP §32), or null
    /// when the character has none. Unlike Position, this frame is the same in every expedition.
    /// </summary>
    public static (uint MapId, Vector3 Local)? GetMapLocation(Player player)
    {
        nint location = GameMemory.Read<nint>(player.Address + Offsets.Character.MapLocation);
        if (location == 0)
            return null;
        return (GameMemory.Read<uint>(location + Offsets.CharacterMapLocation.MapId),
            GameMemory.Read<Vector3>(location + Offsets.CharacterMapLocation.LocalPosition));
    }
}