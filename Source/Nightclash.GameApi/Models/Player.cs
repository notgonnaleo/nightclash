using System.Numerics;
using Nightclash.GameApi.Game;
using Nightclash.GameApi.Repositories;
using Nightclash.Shared;

namespace Nightclash.GameApi.Models;

/// <summary>
/// A player of the session ("CS::PlayerIns"): the local one (LocalPlayer) or another game's, of which we only see a copy.
/// What only works on our own player lives in LocalPlayer, so using it on somebody else does not compile.
/// </summary>
public record Player : Character
{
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
    /// 0 normal, 1 downed (HP 0 while waiting for a revive), 2 getting up after a revive (MEMORY_MAP §6).
    /// </summary>
    public byte CombatState { get; init; }

    /// <summary>
    /// Dead, not downed: HP 0 outside the downed state. HP reaches 0 up to 100 ms before the downed state is set, so a caller
    /// must see this for a moment (Rust build: 800 ms) before calling it a death.
    /// </summary>
    public bool IsDead => HealthPoints == 0 && CombatState != 1;

    // Newly created match players start on R1. Reading the row directly
    // also works for temporary data without a full local inventory.
    public uint StartingRightWeapon =>
        GameMemory.Read<uint>(PlayerRepository.GetGameData(this) + Offsets.PlayerGameData.WeaponIds + sizeof(uint));

    public uint FlaskCharges
    {
        get
        {
            try { return InventoryRepository.FlaskCharges(PlayerRepository.GetGameData(this)); }
            catch (InvalidOperationException) { return 0; }
        }
    }

    public bool IsLocalPlayer => this is LocalPlayer;
    public bool IsInArena => MapId == MapIds.RaidersTourney;
    public bool IsPlayerAtRoundtable => MapId == MapIds.Roundtable;

    /// <summary>
    /// Changes the player's team on this game only.
    /// </summary>
    public void SetTeam(TeamType team) => PlayerRepository.SetTeam(this, team);

    /// <summary>
    /// The player's data: name, level, weapons, inventory. Throws InvalidOperationException while it is still loading.
    /// </summary>
    public PlayerData GetData() => new(PlayerRepository.GetGameData(this));

    /// <summary>
    /// The map id and the tile-local position the game keeps for the player, or null when there is none. Unlike Position, this
    /// frame is the same in every expedition (MEMORY_MAP §32).
    /// </summary>
    public (uint MapId, Vector3 Local)? GetMapLocation() => PlayerRepository.GetMapLocation(this);
}
