namespace Nightclash.GameApi.Models;

/// <summary>
/// How the game came to give the local player kill runes (MEMORY_MAP §21). Every player gets runes for every enemy anyone
/// kills; each game pays its own player, in one of these two ways.
/// </summary>
public enum RuneCreditType
{
    /// <summary>
    /// An enemy near this player died: the game pays this player its runes, whoever killed it.
    /// </summary>
    EnemyNearby,

    /// <summary>
    /// An enemy far from this player died (this game does not even have it; another player's game told it): the game pays this
    /// player anyway, so it is never this player's own kill.
    /// </summary>
    EnemyFarAway,
}
