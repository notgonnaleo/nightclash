using System.Numerics;
using Nightclash.Shared;

namespace Nightclash.GameApi.Models;

/// <summary>
/// A player of the session ("CS::PlayerIns")
/// </summary>
public class Player : Character
{
    /// <summary>
    /// The bots' slots come after the six of the players.
    /// </summary>
    public const int FirstBotSlot = 6;

    /// <summary>
    /// The player position inside the game player list.
    /// </summary>
    public int Slot { get; init; }

    /// <summary>
    /// The player in-game Id for every match he plays
    /// </summary>
    public ulong SessionId { get; init; }

    /// <summary>
    /// The player Steam Profile ID
    /// </summary>
    public ulong SteamId { get; init; }

    /// <summary>
    /// The player's Steam profile name. Not in the game's memory: it comes from Steam, so GetPlayer leaves it null.
    /// </summary>
    public string? SteamName { get; init; }

    /// <summary>
    /// The name the player gave the character, exactly as typed (it can hold the '&lt;' and '&gt;' of the game's text markup).
    /// Null while the player's data is still loading.
    /// </summary>
    public string? GameName { get; init; }

    /// <summary>
    /// The Nightfarer the player plays, null until the player's data is loaded.
    /// </summary>
    public Hero? Hero { get; init; }


    /// <summary>
    /// 0 normal, 1 downed (HP 0 while waiting for a revive), 2 getting up after a revive (MEMORY_MAP §6).
    /// </summary>
    public byte CombatState { get; init; }

    /// <summary>
    /// AKA PlayerData. Null while the player's data is still loading.
    /// </summary>
    public Stats? Stats { get; init; }

    /// <summary>
    /// The ultimate art's gauge. Null when it does not read as a real gauge (still loading).
    /// </summary>
    public Ultimate? Ultimate { get; init; }

    /// <summary>
    /// Where the player is on the island in a frame that is the same in every expedition (unlike Position). Null when the
    /// game has none for them (MEMORY_MAP §32).
    /// </summary>
    public MapLocation? MapLocation { get; init; }

    /// <summary>
    /// The revive bar and the bleed-out clock while the player is downed or getting up (CombatState 1 or 2); null otherwise.
    /// </summary>
    public DownedState? Downed { get; init; }

    /// <summary>
    /// Dead, not downed: HP 0 outside the downed state. HP reaches 0 up to 100 ms before the downed state is set, so a caller
    /// must see this for a moment before calling it a death.
    /// </summary>
    public bool IsDead => HealthPoints == 0 && CombatState != 1;
    public bool IsLocalPlayer => Slot == 0;

    /// <summary>
    /// A Nightfarer the game's AI plays (BotRepository): it is in no session and only on the game that created it.
    /// </summary>
    public bool IsBot => Slot >= FirstBotSlot;

    public bool IsInArena => MapId == MapIds.RaidersTourney;
    public bool IsPlayerAtRoundtable => MapId == MapIds.Roundtable;
}

public class Stats
{
    public uint Level { get; init; }
    public uint MaxHealthPoints { get; init; }
    public uint MarkerOwnerId { get; init; } // Does it even make sense having this shit here lol
    public uint Runes { get; init; }
    public int Flasks { get; init; }
}

public class Ultimate
{
    public float ChargeCurrentAmount { get; init; } // the charge now
    public float ChargeTotalAmountRequired { get; init; } // the charge a full gauge holds
}

public class MapLocation
{
    public uint TileMapId { get; init; } // the island tile, 0x3CXXYYV0 = m60_XX_YY_V0
    public Vector3 PositionInTile { get; init; } // meters from that tile's centre
}