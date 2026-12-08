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
    /// On this static class we are storing offsets that doesn't really lives inside an specific group like WorldChrMan or Chr,
    /// this means that every offset in this class is a value direct on the game exe.
    /// </summary>
    public static class Executable
    {
        public const int WorldChrManSlot = 0x3C0F0A8;
        public const int PlayerClassTable = 0x2C307F8;
    }

    /// <summary>
    /// Also known as "WorldChrMan"
    /// </summary>
    public static class WorldCharacterManager
    {
        public const int PlayerListCapacity = 0x9A50;
        public const int PlayerListEntries = 0x9A58;
        public const int PlayerListEntrySize = 0x10;
    }

    /// <summary>
    /// Also known as "Chr"
    /// </summary>
    public static class Character
    {
        public const int Handle = 0x08;
        public const int Type = 0x70;
        public const int Team = 0x74;
        public const int SessionId = 0x78;
        public const int Modules = 0x1B8;
    }

    /// <summary>
    /// Also knwon as "CSChrDataModule"
    /// </summary>
    public static class CharacterDataModule
    {
        public const int Hp = 0x140;
        public const int MaxHp = 0x144;
    }
}
