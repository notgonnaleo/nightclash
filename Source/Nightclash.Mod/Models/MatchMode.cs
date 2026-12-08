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
