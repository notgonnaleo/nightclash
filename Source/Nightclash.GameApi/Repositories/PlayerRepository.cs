using System.Numerics;
using Nightclash.GameApi.Game;
using Nightclash.GameApi.Models;

namespace Nightclash.GameApi.Repositories;

/// <summary>
/// Reads the players from memory and changes them in the game. Player is only the data; the mod calls this to act on it.
/// A write lasts only on this game's own player (slot 0) unless its comment says otherwise: the other players belong to
/// their own games, which write over what we change here.
/// </summary>
public static class PlayerRepository
{
    /// <summary>
    /// Get player by in-game session slot.
    /// </summary>
    /// <param name="slot"></param>
    /// <returns></returns>
    public static Player? GetPlayer(int slot) => GetPlayers().FirstOrDefault(player => player.Slot == slot);
        
    /// <summary>
    /// Get player by SteamID. 
    /// </summary>
    /// <param name="steamId"></param>
    /// <returns></returns>
    public static Player? GetPlayerBySteamId(ulong steamId) => steamId == 0 ? null : GetPlayers().FirstOrDefault(player => player.SteamId == steamId);

    /// <summary>
    /// Where this character's game data (name, level, runes, inventory) is in memory, or 0 while it is not loaded.
    /// </summary>
    private static nint GetGameDataAddress(nint playerAddress)
    {
        nint modules = GameMemory.Read<nint>(playerAddress + Offsets.Character.Modules);
        nint physicsModule = GameMemory.Read<nint>(modules + Offsets.CharacterModule.Physics);

        if (GameMemory.Read<nint>(physicsModule) != GameMemory.ExeBase + Offsets.Executable.PhysicsModuleClassTable)
        {
            return 0; // the character is being unloaded: its memory can't be trusted            
        }

        return GameMemory.Read<nint>(playerAddress + Offsets.Player.GameData);
    }

    /// <summary>
    /// GAME THREAD. Sets the player's level and everything that follows from it (attributes, max HP / FP / stamina).
    /// Current HP / FP are not refilled. False when the player's data is not loaded.
    /// </summary>
    public static unsafe bool UpdateLevel(Player player, int level)
    {
        nint gameData = GetGameDataAddress(player.Address);
        if (gameData == 0)
        {
            return false;
        }

        var setLevel = (delegate* unmanaged<nint, int, ulong>)(GameMemory.ExeBase + Offsets.GameFunctions.SetLevel);
        var recalculateStats = (delegate* unmanaged<nint, ulong>)(GameMemory.ExeBase + Offsets.GameFunctions.RecalculateStats);

        setLevel(gameData, level);
        GameMemory.Write(gameData + Offsets.PlayerGameData.LevelReached, level);
        recalculateStats(gameData); // When you update the player level it changes other attributes of the player stats (Damage, Max Hp, Stamina) so we need it to recalculate then.
        return true;
    }

    /// <summary>
    /// Sets the rune count the HUD shows at the top right. False when the player's data is not loaded.
    /// Only lasts on this game's own player.
    /// </summary>
    public static bool UpdateRunes(Player player, uint runes)
    {
        nint gameData = GetGameDataAddress(player.Address);
        if (gameData == 0)
        {
            return false;
        }

        GameMemory.Write(gameData + Offsets.PlayerGameData.Runes, runes);
        return true;
    }

    /// <summary>
    /// GAME THREAD. Kills the player at once, with no downed state, as a fall off a cliff does: the player gets SpEffect 102130
    /// ("die at once": the player script then skips the down and ends one already running, archive/research/M5-8-death.md),
    /// then the game's own "force character death" (event command 2004[4]) takes HP to 0. The SpEffect is taken off again
    /// about 2 s later, or every later 0 HP would kill at once too. Only works on this game's own player: another player's HP
    /// belongs to their game. False when the player is no longer in the game or the game build does not match (nothing is called).
    /// </summary>
    public static unsafe bool KillPlayer(Player player)
    {
        // The first bytes of the three game functions on 1.03.3: a patched game moves them, and calling a wrong address crashes.
        if (GetPhysicsModuleAddress(player) == 0
            || !HasExpectedBytes(Offsets.GameFunctions.ForceDeath, [0x48, 0x85, 0xC9, 0x74, 0x12, 0x84, 0xD2, 0x75, 0x07, 0x80, 0x89, 0xF4])
            || !HasExpectedBytes(Offsets.GameFunctions.AddSpEffect, [0x48, 0x89, 0x74, 0x24, 0x18, 0x57, 0x48, 0x83, 0xEC, 0x20, 0x8B, 0xF2])
            || !HasExpectedBytes(Offsets.GameFunctions.RemoveSpEffect, [0x48, 0x89, 0x5C, 0x24, 0x18, 0x56, 0x48, 0x83, 0xEC, 0x20, 0x8B, 0xF2]))
        {
            return false;
        }

        const int InstantDeathSpEffect = 102130;
        const byte NormalDeath = 1; // 0 would also mark the death "no runes" on the character
        const int MillisecondsBeforeRemoving = 2000; // the player script has long decided by then

        ((delegate* unmanaged<nint, int, byte>)(GameMemory.ExeBase + Offsets.GameFunctions.AddSpEffect))(player.Address, InstantDeathSpEffect);
        ((delegate* unmanaged<nint, byte, void>)(GameMemory.ExeBase + Offsets.GameFunctions.ForceDeath))(player.Address, NormalDeath);

        // The removal goes back to the game thread, and only if the player is still in the game then.
        Task.Delay(MillisecondsBeforeRemoving).ContinueWith(_ => GameThread.Enqueue(() =>
        {
            if (GetPhysicsModuleAddress(player) != 0)
                ((delegate* unmanaged<nint, int, byte>)(GameMemory.ExeBase + Offsets.GameFunctions.RemoveSpEffect))(player.Address, InstantDeathSpEffect);
        }));
        return true;
    }

    /// <summary>
    /// True when the game function starts with these bytes (the code we know, not another build).
    /// </summary>
    private static bool HasExpectedBytes(int function, byte[] bytes)
    {
        for (int index = 0; index < bytes.Length; index++)
        {
            if (GameMemory.Read<byte>(GameMemory.ExeBase + function + index) != bytes[index])
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>
    /// Get all players found at the in-game session. 
    /// </summary>
    /// <returns></returns>
    public static List<Player> GetPlayers()
    {
        const int MaxPlayerSlots = 6; // Today we rely on SeamlessCoop, and it's capped to 6 players, So we also work based on that.
        var players = new List<Player>();

        nint worldCharacterManager = GameMemory.Read<nint>(GameMemory.ExeBase + Offsets.Executable.WorldChrManSlot);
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
                players.Add(GetPlayer(slot, address, gridOrigin));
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

    /// <summary>
    /// Get player information using in-game slot position, memory address and grid coords
    /// work with this only at GameApi level since it rely on touching memory directly.
    /// </summary>
    /// <param name="slot"></param>
    /// <param name="address"></param>
    /// <param name="gridOrigin"></param>
    /// <returns></returns>
    /// <exception cref="InvalidOperationException"></exception>
    private static Player GetPlayer(int slot, nint address, Vector3 gridOrigin)
    {
        nint classTable = GameMemory.Read<nint>(address);
        
        if(classTable != GameMemory.ExeBase + Offsets.Executable.PlayerClassTable)
            throw new InvalidOperationException($"slot {slot}: 0x{address:X} is not a player");

        nint modules = GameMemory.Read<nint>(address + Offsets.Character.Modules);
        nint physicsModule = GameMemory.Read<nint>(modules + Offsets.CharacterModule.Physics);
        nint characterDataModule = GameMemory.Read<nint>(modules);

        // Picks the parent (Character's Session), We do this to grab the Steam ID with the data provided by the 
        // game own network and character memory addresses
        nint session = GameMemory.Read<nint>(address + Offsets.Player.Session);
        
        // The game only fills the local player's Steam ID once we are at an expedition: at the Roundtable it is zero.
        // Other players can have zero too, which means unknown player. The mod finds its own player by slot instead (PlayerService).
        ulong steamId = 0;
        if(session != 0)
            steamId = GameMemory.Read<ulong>(session + Offsets.CharacterSession.SteamId);

        // The player's data (name, level, runes) loads after the character: until then GameName and Stats stay null.
        nint gameData = GetGameDataAddress(address);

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
            CombatState = GameMemory.Read<byte>(address + Offsets.Player.CombatState),
            LastAttacker = GetAttackerPlayerHandle(address + Offsets.Character.LastAttacker),
            DowningAttacker = GetAttackerPlayerHandle(address + Offsets.Character.DowningAttacker),
            GameName = gameData == 0 ? null : GetGameName(gameData),
            Stats = gameData == 0 ? null : new Stats
            {
                Level = GameMemory.Read<uint>(gameData + Offsets.PlayerGameData.Level),
                MaxHealthPoints = GameMemory.Read<uint>(gameData + Offsets.PlayerGameData.MaxHp),
                MarkerOwnerId = GameMemory.Read<uint>(gameData + Offsets.PlayerGameData.MapId),
                Runes = GameMemory.Read<uint>(gameData + Offsets.PlayerGameData.Runes),
            },
            Ultimate = GetUltimate(modules),
            MapLocation = GetMapLocation(address),
            Downed = GetDownedState(address),
        };
    }

    /// <summary>
    /// The revive bar and the bleed-out clock, only while the player is downed (CombatState 1) or getting up (2): the rest
    /// of the time these values mean nothing.
    /// </summary>
    private static DownedState? GetDownedState(nint playerAddress)
    {
        byte combatState = GameMemory.Read<byte>(playerAddress + Offsets.Player.CombatState);
        if (combatState is not (1 or 2))
        {
            return null;
        }

        return new DownedState
        {
            ReviveBar = GameMemory.Read<float>(playerAddress + Offsets.Player.ReviveBar),
            BleedOutClock = GameMemory.Read<float>(playerAddress + Offsets.Player.BleedOutClock),
            BleedOutPause = GameMemory.Read<float>(playerAddress + Offsets.Player.BleedOutPause),
            RevivedBy = GetAttackerPlayerHandle(playerAddress + Offsets.Player.Reviver),
        };
    }

    /// <summary>
    /// The island tile the player is on and the position inside it (MEMORY_MAP §32), or null when the game has none for them.
    /// </summary>
    private static MapLocation? GetMapLocation(nint playerAddress)
    {
        nint location = GameMemory.Read<nint>(playerAddress + Offsets.Player.MapLocation);
        if (location == 0)
        {
            return null;
        }

        return new MapLocation
        {
            TileMapId = GameMemory.Read<uint>(location + Offsets.CharacterMapLocation.MapId),
            PositionInTile = GameMemory.Read<Vector3>(location + Offsets.CharacterMapLocation.LocalPosition),
        };
    }

    /// <summary>
    /// Get in-game character save name. 
    /// </summary>
    /// <param name="gameData"></param>
    /// <returns></returns>
    static string GetGameName(nint gameData)
    {
        const int NameUnits = 16;

        var text = new System.Text.StringBuilder(NameUnits);
        for (int unit = 0; unit < NameUnits; unit++)
        {
            char c = (char)GameMemory.Read<ushort>(gameData + Offsets.PlayerGameData.Name + unit * 2);
            if (c == '\0')
                break;
            text.Append(c);
        }
        return text.ToString();
    }

    /// <summary>
    /// Sets the player's team on this game only: it decides whether this game treats them as a friend or a rival.
    /// False when the player is no longer in the game.
    /// </summary>
    public static bool UpdateTeamType(Player player, TeamType team)
    {
        if (GameMemory.Read<nint>(player.Address) != GameMemory.ExeBase + Offsets.Executable.PlayerClassTable)
        {
            return false;            
        }

        GameMemory.Write(player.Address + Offsets.Character.Team, team);
        return true;
    }

    /// <summary>
    /// Sets the team of the characters that belong to a player, on this game only: the beast the Executor turns into and the
    /// Revenant's family. The game counts them as friends of every player, so a rival's would not hurt us. The game can create
    /// them again during a match, with the old team, so this must be repeated. Returns how many changed.
    /// </summary>
    public static int UpdateCompanionTeams(Player owner, TeamType team)
    {
        const int reservedGroups = 2; // the list starts with two groups that belong to no player
        const int groupSize = 10; // each player has a group of 10 places: 0 to 2 the family, 3 the beast, 4 to 9 copies of other characters

        int changed = 0;
        try
        {
            nint worldCharacterManager = GameMemory.Read<nint>(GameMemory.ExeBase + Offsets.Executable.WorldChrManSlot);
            nint gameData = GetGameDataAddress(owner.Address);
            if (worldCharacterManager == 0 || gameData == 0)
            {
                return 0;
            }

            uint capacity = GameMemory.Read<uint>(worldCharacterManager + Offsets.WorldCharacterManager.CompanionListCapacity);
            nint entries = GameMemory.Read<nint>(worldCharacterManager + Offsets.WorldCharacterManager.CompanionListEntries);
            byte ownerNumber = GameMemory.Read<byte>(gameData + Offsets.PlayerGameData.MapId); // the game uses only this byte too
            int group = (ownerNumber + reservedGroups) * groupSize;
            if (entries == 0 || group + groupSize > capacity)
            {
                return 0;
            }

            for (int place = 0; place < groupSize; place++)
            {
                nint address = GameMemory.Read<nint>(entries + (group + place) * Offsets.WorldCharacterManager.PlayerListEntrySize);
                if (address == 0)
                {
                    continue;
                }

                TeamType current = GameMemory.Read<TeamType>(address + Offsets.Character.Team);
                if (current != TeamType.RoundtablePlayer && current != TeamType.SpiritSummon)
                {
                    continue; // already changed, or something we do not understand: leave it alone
                }

                GameMemory.Write(address + Offsets.Character.Team, team);
                changed++;
            }
        }
        catch (InvalidOperationException)
        {
            // The player or the character left the game while we were reading it: try again next tick.
        }
        return changed;
    }

    /// <summary>
    /// Makes rivals (Indiscriminate) and co-op players only enemies of each other on this game. The game's default counts them as
    /// friends too, so a rival also gets what is meant for allies: heals, buffs, Revenant's immortality, the Undertaker's extra
    /// ultimate. Returns true when the rule changed.
    /// </summary>
    public static bool UpdateRivalsToOnlyEnemies()
    {
        bool fromPlayer = UpdateTeamRelationToEnemy(TeamType.Coop, TeamType.Indiscriminate);
        bool fromRival = UpdateTeamRelationToEnemy(TeamType.Indiscriminate, TeamType.Coop);
        return fromPlayer || fromRival;
    }

    /// <summary>
    /// How the attacks and effects of one team treat another team: from "friend and enemy" to only "enemy".
    /// </summary>
    private static bool UpdateTeamRelationToEnemy(TeamType owner, TeamType target)
    {
        const int teamCount = 81;
        int cell = (int)owner * teamCount + (int)target;
        nint cellAddress = GameMemory.ExeBase + Offsets.Executable.TeamRelationTable + cell * 8;

        // Anything else there means it is already changed, or this is another game version: leave it alone.
        if (GameMemory.Read<nint>(cellAddress) != GameMemory.ExeBase + Offsets.Executable.TeamRelationFriendAndEnemy)
        {
            return false;
        }

        GameMemory.Write(cellAddress, GameMemory.ExeBase + Offsets.Executable.TeamRelationEnemy);
        return true;
    }

    /// <summary>
    /// Adds amount to the player's current HP (negative takes HP away), kept between 0 and the max HP.
    /// Returns the HP after the change, or null when the player is no longer in the game.
    /// </summary>
    public static uint? UpdateCurrentHealthPoints(Player player, int amount)
    {
        if (GameMemory.Read<nint>(player.Address) != GameMemory.ExeBase + Offsets.Executable.PlayerClassTable)
        {
            return null;
        }

        nint data = GameMemory.Read<nint>(GameMemory.Read<nint>(player.Address + Offsets.Character.Modules) + Offsets.CharacterModule.Data);
        uint now = GameMemory.Read<uint>(data + Offsets.CharacterDataModule.Hp);
        uint max = GameMemory.Read<uint>(data + Offsets.CharacterDataModule.MaxHp);
        uint remaining = (uint)Math.Clamp((long)now + amount, 0, max);
        GameMemory.Write(data + Offsets.CharacterDataModule.Hp, remaining);
        return remaining;
    }

    /// <summary>
    /// The ultimate art's gauge, read from the character's modules; null when it does not read as a real gauge.
    /// </summary>
    private static Ultimate? GetUltimate(nint modules)
    {
        const float MaxUltimateNeeded = 1.0e6f; // a full gauge above this is garbage memory, not a real gauge

        nint gauges = GameMemory.Read<nint>(modules + Offsets.CharacterModule.Gauges);
        if (gauges == 0)
            return null;

        float charge = GameMemory.Read<float>(gauges + Offsets.CharacterGauges.UltimateCharge);
        float needed = GameMemory.Read<float>(gauges + Offsets.CharacterGauges.UltimateNeeded);
        bool real = float.IsFinite(needed) && needed > 0 && needed <= MaxUltimateNeeded && float.IsFinite(charge) && charge >= 0 && charge <= needed;
        return real ? new Ultimate { ChargeCurrentAmount = charge, ChargeTotalAmountRequired = needed } : null;
    }

    /// <summary>
    /// Sets the ultimate art's charge, kept between 0 and a full gauge. Returns the charge written, or null when the player
    /// is no longer in the game or has no real gauge.
    /// </summary>
    public static float? UpdateUltimateCharge(Player player, float charge)
    {
        if (GameMemory.Read<nint>(player.Address) != GameMemory.ExeBase + Offsets.Executable.PlayerClassTable)
        {
            return null;
        }

        nint gauges = GameMemory.Read<nint>(GameMemory.Read<nint>(player.Address + Offsets.Character.Modules) + Offsets.CharacterModule.Gauges);
        if (gauges == 0)
        {
            return null;
        }

        float needed = GameMemory.Read<float>(gauges + Offsets.CharacterGauges.UltimateNeeded);
        if (!float.IsFinite(needed) || needed <= 0)
        {
            return null;
        }

        float next = Math.Clamp(charge, 0, needed);
        GameMemory.Write(gauges + Offsets.CharacterGauges.UltimateCharge, next);
        return next;
    }
    
    /// <summary>
    /// Writes "nobody" into who hit this player last. The game never clears it by itself, so the mod clears it after
    /// reading it: the next hit then shows up as a new one. False when the player is no longer in the game.
    /// </summary>
    public static bool ClearLastAttacker(Player player)
    {
        if (GameMemory.Read<nint>(player.Address) != GameMemory.ExeBase + Offsets.Executable.PlayerClassTable)
        {
            return false;
        }

        GameMemory.Write(player.Address + Offsets.Character.LastAttacker, ulong.MaxValue);
        return true;
    }

    /// <summary>
    /// The attacker's Handle stored in a character field, or null for nobody (the game writes either 0 or ulong.MaxValue).
    /// </summary>
    private static ulong? GetAttackerPlayerHandle(nint attackerFieldAddress)
    {
        ulong handle = GameMemory.Read<ulong>(attackerFieldAddress);
        return handle == 0 || handle == ulong.MaxValue ? null : handle;
    }

    /// <summary>
    /// Moves the player to a position, in the same meters as Player.Position. False when the player is no longer in the game.
    /// Only lasts on this game's own player: another player's position comes from their game and is written over.
    /// The game can undo a move (TRAPS), so read the position back before trusting it.
    /// </summary>
    public static bool UpdatePosition(Player player, Vector3 position)
    {
        nint physicsModule = GetPhysicsModuleAddress(player);
        if (physicsModule == 0)
        {
            return false;
        }

        // The reverse of GetPlayer: the game keeps the position plus the grid origin (see the comment on Position there).
        Vector3 gridOrigin = GameMemory.Read<Vector3>(player.Address + Offsets.Character.GridOrigin);
        GameMemory.Write(physicsModule + Offsets.CharacterPhysicsModule.Position, position + gridOrigin);
        return true;
    }

    /// <summary>
    /// Turns the player to face a direction, in degrees around the vertical axis (+90 faces -x), without moving them.
    /// False when the player is no longer in the game. Only lasts on this game's own player, as UpdatePosition.
    /// </summary>
    public static bool UpdateFacingAngle(Player player, float degrees)
    {
        nint physicsModule = GetPhysicsModuleAddress(player);
        if (physicsModule == 0)
        {
            return false;
        }

        // The game keeps the facing as a quaternion (a rotation): standing up, it is a turn of "degrees" around the y axis.
        float half = degrees * MathF.PI / 360f;
        GameMemory.Write(physicsModule + Offsets.CharacterPhysicsModule.Orientation, new Quaternion(0f, MathF.Sin(half), 0f, MathF.Cos(half)));
        return true;
    }

    /// <summary>
    /// Whether the pad and keyboard can move the player and start its actions (attacks, rolls, items). False freezes them in
    /// place. Returns false when the player is no longer in the game. Only matters on this game's own player: nobody else's
    /// character is driven by this game's pad.
    /// </summary>
    public static bool UpdateControlsEnabled(Player player, bool enabled)
    {
        if (GameMemory.Read<nint>(player.Address) != GameMemory.ExeBase + Offsets.Executable.PlayerClassTable)
        {
            return false;
        }

        // Two bits in one byte of the character: "no actions" and "no movement". Only those two change; the other bits stay.
        const byte FrozenBits = Offsets.Character.NoActions | Offsets.Character.NoMovement;
        nint flagsAddress = player.Address + Offsets.Character.ControlFlags;
        byte now = GameMemory.Read<byte>(flagsAddress);
        byte wanted = (byte)(enabled ? now & ~FrozenBits : now | FrozenBits);
        if (wanted != now)
        {
            GameMemory.Write(flagsAddress, wanted);
        }

        return true;
    }

    /// <summary>
    /// Whether attacks, rolls and sprints cost this game's own player stamina out of battle too. The game's default is false. It
    /// counts a battle by its music (enemies on alert, a boss), never by another player's hits. Returns true when the rule changed.
    /// </summary>
    public static bool UpdateStaminaCostOutOfBattle(bool enabled)
    {
        nint ruleAddress = GameMemory.ExeBase + Offsets.Executable.NoStaminaCostOutOfBattle;
        byte wanted = (byte)(enabled ? 0 : 1); // the game's own setting says the opposite: 1 = no cost
        if (GameMemory.Read<byte>(ruleAddress) == wanted)
        {
            return false;
        }

        GameMemory.Write(ruleAddress, wanted);
        return true;
    }

    /// <summary>
    /// GAME THREAD. Sends this game's own player data (level, equipment) to the other games of the session, so they draw the
    /// change. Our changes never send it by themselves. False when the game build does not match (the function is not called).
    /// </summary>
    public static unsafe bool BroadcastLocalPlayerData()
    {
        // The first bytes of the game's function on 1.03.3: a patched game moves it, and calling a wrong address crashes.
        byte[] expectedFirstBytes = [0x48, 0x89, 0x5C, 0x24, 0x08, 0x57, 0x48, 0x81, 0xEC, 0x40, 0x02, 0x00];
        for (int index = 0; index < expectedFirstBytes.Length; index++)
        {
            if (GameMemory.Read<byte>(GameMemory.ExeBase + Offsets.GameFunctions.SendPlayerData + index) != expectedFirstBytes[index])
            {
                return false;
            }
        }

        ((delegate* unmanaged<byte>)(GameMemory.ExeBase + Offsets.GameFunctions.SendPlayerData))();
        return true;
    }

    /// <summary>
    /// Where the player's physics module is (the part of the character that holds its position and facing), or 0 when the
    /// player is no longer in the game or the module is not what we expect.
    /// </summary>
    private static nint GetPhysicsModuleAddress(Player player)
    {
        if (GameMemory.Read<nint>(player.Address) != GameMemory.ExeBase + Offsets.Executable.PlayerClassTable)
        {
            return 0;
        }

        nint modules = GameMemory.Read<nint>(player.Address + Offsets.Character.Modules);
        nint physicsModule = GameMemory.Read<nint>(modules + Offsets.CharacterModule.Physics);
        if (GameMemory.Read<nint>(physicsModule) != GameMemory.ExeBase + Offsets.Executable.PhysicsModuleClassTable)
        {
            return 0;
        }

        return physicsModule;
    }
}