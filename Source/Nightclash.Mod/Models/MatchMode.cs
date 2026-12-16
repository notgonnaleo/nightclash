namespace Nightclash.Mod.Models;

/// <summary>
/// Which of our cards the current expedition was started from.
/// </summary>
public enum MatchMode
{
    /// <summary>
    /// Not one of our cards (or no expedition yet).
    /// </summary>
    None,
    Arena,
    BattleRoyale,
    FreeForAll,
}

public static class MatchModes
{
    /// <summary>
    /// Played in the arena, in rounds: the Arena and its Free-for-All.
    /// </summary>
    public static bool IsArena(this MatchMode mode) => mode is MatchMode.Arena or MatchMode.FreeForAll;
}
