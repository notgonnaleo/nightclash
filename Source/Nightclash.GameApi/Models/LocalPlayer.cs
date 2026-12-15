using System.Numerics;
using Nightclash.GameApi.Repositories;

namespace Nightclash.GameApi.Models;

/// <summary>
/// The player of this game (slot 0). Only it can be moved, healed or given items: the other players belong to their own games,
/// which would overwrite what we write here.
/// </summary>
public sealed record LocalPlayer : Player
{
    /// <summary>
    /// Live: the bleed-out and the revive bar.
    /// </summary>
    public DownedState Downed => new(Address);

    /// <summary>
    /// Sets LastAttacker back to nobody. The game never does: damage without an attacker (the Night's Tide, a fall, poison)
    /// leaves the last one there, also after a respawn, so it would look like their hit.
    /// </summary>
    public void ForgetLastAttacker() => PlayerRepository.ForgetLastAttacker(this);

    public void SetHealthPoints(uint healthPoints) => PlayerRepository.SetLocalHp(this, healthPoints);

    /// <summary>
    /// Moves the player, facing a heading (degrees; in this game +90 faces -x). No heading = the player keeps theirs.
    /// The game can undo a move (TRAPS), so read the position back before trusting it.
    /// </summary>
    public void Teleport(Vector3 position, float? yawDegrees) => PlayerRepository.SetLocalPosition(this, position, yawDegrees);

    /// <summary>
    /// Turns the player to a heading (degrees, as in Teleport) without moving them.
    /// </summary>
    public void SetYaw(float yawDegrees) => PlayerRepository.SetLocalYaw(this, yawDegrees);

    /// <summary>
    /// The ultimate art's gauge now, null when it does not read as a real one.
    /// </summary>
    public UltimateGauge? GetUltimate() => PlayerRepository.GetUltimate(this);

    /// <inheritdoc cref="Player.GetData"/>
    public new LocalPlayerData GetData() => new(PlayerRepository.GetGameData(this));

    /// <summary>
    /// GetData without the "is it loaded?" check, for a job on the game thread while the player is dying or coming back.
    /// </summary>
    public LocalPlayerData GetDataUnchecked() => new(PlayerRepository.GetGameDataUnchecked(this));
}
