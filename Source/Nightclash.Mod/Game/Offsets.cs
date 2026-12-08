namespace Nightclash.Mod.Game;

/// <summary>
/// Every game address the mod uses, as an offset from the exe's base address (<see cref="GameModule.Base"/>).
/// All verified on exe 1.3.3.0 (game 1.03.3); a game patch can move any of them.
/// Source of each one: .claude/re/MEMORY_MAP.md, section named in its comment. - I will probably update the path later.
/// An offset is never the full value we need, it's just the key piece that we add to the address that we are looking. 
/// </summary>
public static class Offsets
{
    /// <summary>
    /// The only exe version these offsets were verified on. Any other version: the mod reads nothing.
    /// </summary>
    public const string GameVersion = "1.3.3.0";

    /// <summary>
    /// On this static class we are storing offsets that doesn't really lives inside an specific group like WorldChrMan or Chr,
    /// this means that every offset in this class is a value direct on the game exe.
    /// </summary>
    public static class Executable
    {
        public const int WorldChrManSlot = 0x3C0F0A8;
        public const int PlayerClassTable = 0x2C307F8;
        public const int EventFlagManager = 0x3C115A8;
    }

    /// <summary>
    /// Also known as "CSEventFlagMan"
    /// </summary>
    public static class EventFlagManager
    {
        public const int Divisor = 0x1C; // flags per group (1000): group = flag / divisor
        public const int BlockSize = 0x20;
        public const int BlockCount = 0x24;
        public const int Blocks = 0x28;
        public const int TreeHead = 0x38;
        public const int TreeSize = 0x40;
    }

    /// <summary>
    /// Not really a game class library but it's used with the EventFlagManager 
    /// Anyways, shoutout to Chain's fromsoftware-rs (Elden Ring) for the values for both EventFlagManager 
    /// and EventFlagTreeNode
    /// </summary>
    public static class EventFlagTreeNode
    {
        public const int Parent = 0x08; 
        public const int Left = 0x00; // child with a smaller group
        public const int Right = 0x10; // child with a bigger group
        public const int IsEnd = 0x19;
        public const int Group = 0x20;
        public const int LocationMode = 0x28; // 1 = block index into Blocks, 2 = the block own address
        public const int Location = 0x30;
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
        public const int Session = 0x5D0;
        public const int Handle = 0x08;
        public const int Type = 0x70;
        public const int Team = 0x74;
        public const int SessionId = 0x78;
        public const int Modules = 0x1B8;
        public const int GridOrigin = 0x80;
    }

    /// <summary>
    /// Player session object, for now identified through SeamlessCoop as (vtable exe+0x2CA4A10)
    /// </summary>
    public static class CharacterSession
    {
        public const int SteamId = 0x08;
    }

    /// <summary>
    /// The character's module list: a plain row of pointers, no class (so no name in the exe).
    /// Elden Ring modders call it "ChrModules".
    /// </summary>
    public static class CharacterModule
    {
        public const int Data = 0x00; // Not really used at all but it exists so we have it here to remember it makes part of the list.
        public const int Physics = 0x68;
    }

    /// <summary>
    /// Also knwon as "CSChrDataModule"
    /// </summary>
    public static class CharacterDataModule
    {
        public const int Hp = 0x140;
        public const int MaxHp = 0x144;
    }

    /// <summary>
    /// Also knwon as "CSChrPhysicsModule"
    /// </summary>
    public static class CharacterPhysicsModule
    {
        public const int Position = 0x70;
    }
}
