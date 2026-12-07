namespace Nightclash.Mod.Game;

/// <summary>
/// Every game address the mod uses, as an offset from the exe's base address (<see cref="GameModule.Base"/>).
/// All verified on exe 1.3.3.0 (game 1.03.3); a game patch can move any of them.
/// Source of each one: .claude/re/MEMORY_MAP.md, section named in its comment.
/// </summary>
public static class Offsets
{
    /// <summary>The only exe version these offsets were verified on. Any other version: the mod reads nothing.</summary>
    public const string GameVersion = "1.3.3.0";

    /// <summary>
    /// MEMORY_MAP §1: the slot that holds the pointer to WorldChrMan (the character manager).
    /// Empty (0) at the title screen; the game re-creates the object on every area load, so read it again every time.
    /// </summary>
    public const int WorldChrManSlot = 0x3C0F0A8;
}
