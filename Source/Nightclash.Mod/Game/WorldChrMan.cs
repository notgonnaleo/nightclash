namespace Nightclash.Mod.Game;

/// <summary>
/// WorldChrMan: the game's character manager. It holds every character loaded in the world (players and enemies).
/// MEMORY_MAP §1 and §2.
/// </summary>
public static class WorldChrMan
{
    /// <summary>
    /// Current address of WorldChrMan, or 0 when there is none (title screen, loading).
    /// Safe to read at any time: the slot is inside the exe itself, so it is always readable.
    /// </summary>
    public static unsafe nint Address(GameModule game)
    {
        nint slot = game.Base + Offsets.WorldChrManSlot;
        return *(nint*)slot;
    }
}
