using Nightclash.GameApi.Game;

namespace Nightclash.GameApi.Repositories;

/// <summary>
/// The game's event flags: thousands of numbered on / off switches the game reads to know what happened and what to do
/// ("this boss is dead", "this door is open", "all Sites of Grace are off", "show the defeat screen"). The mod reads them
/// and flips them.
/// The game keeps them in groups of 1000 (flag 10007500 is number 500 of group 10007), each group in its own block of bytes,
/// 8 flags per byte. The groups hang in a search tree the game builds once a world is loaded: no flag can be read at the
/// title screen or during a loading.
/// </summary>
public static class EventFlagRepository
{
    /// <summary>
    /// Where one flag lives: the byte that holds it and the bit of that byte that is this flag.
    /// </summary>
    private readonly record struct FlagBit(nint Address, byte Mask);

    /// <summary>
    /// Whether the flag is on. Null when the flags cannot be read now (title screen, loading) or the game has no such flag.
    /// </summary>
    public static bool? IsFlagOn(uint flag)
    {
        if (FindFlagBit(flag) is not { } bit)
            return null;
        return (GameMemory.Read<byte>(bit.Address) & bit.Mask) != 0;
    }

    /// <summary>
    /// Turns the flag on or off. False when the flags cannot be changed now (title screen, loading) or the game has no
    /// such flag.
    /// </summary>
    public static bool UpdateFlag(uint flag, bool on)
    {
        if (FindFlagBit(flag) is not { } bit)
            return false;

        // Only this flag's bit changes; the other 7 bits of the byte are other flags.
        byte value = GameMemory.Read<byte>(bit.Address);
        byte updated = on ? (byte)(value | bit.Mask) : (byte)(value & ~bit.Mask);
        if (updated != value)
            GameMemory.Write(bit.Address, updated);
        return true;
    }

    /// <summary>
    /// The byte and bit of a flag, or null when the flags are not loaded or the flag's group has no storage.
    /// </summary>
    private static FlagBit? FindFlagBit(uint flag)
    {
        nint manager = GameMemory.Read<nint>(GameMemory.ExeBase + Offsets.Executable.EventFlagManager);
        if (manager == 0)
            return null;

        uint divisor = GameMemory.Read<uint>(manager + Offsets.EventFlagManager.Divisor); // flags per group (1000)
        uint group = flag / divisor; // 10007500 / 1000 = 10007
        uint position = flag % divisor; // 10007500 % 1000 = 500

        if (FindFlagGroup(manager, group) is not { } block)
            return null;
        return new FlagBit(block + (int)(position / 8), (byte)(1 << (7 - (int)(position % 8))));
    }

    /// <summary>
    /// Where the game keeps a group's block of bytes: found in the game's search tree of groups. Null when the group is not
    /// in the tree or is kept in a way we do not know.
    /// </summary>
    private static nint? FindFlagGroup(nint manager, uint group)
    {
        const int MaxTreeDepth = 64; // a real tree is far shallower: deeper means the memory is not a tree
        const uint KeptAtAddress = 2; // the node holds the block's address
        const uint KeptInSharedBlocks = 1; // the node holds the block's index among the manager's blocks

        nint head = GameMemory.Read<nint>(manager + Offsets.EventFlagManager.TreeHead);
        nint node = GameMemory.Read<nint>(head + Offsets.EventFlagTreeNode.Parent);

        for (int depth = 0; depth < MaxTreeDepth && node != head; depth++)
        {
            if (GameMemory.Read<byte>(node + Offsets.EventFlagTreeNode.IsEnd) != 0)
                break;

            uint key = GameMemory.Read<uint>(node + Offsets.EventFlagTreeNode.Group);
            if (key != group)
            {
                int child = group < key ? Offsets.EventFlagTreeNode.Left : Offsets.EventFlagTreeNode.Right;
                node = GameMemory.Read<nint>(node + child);
                continue;
            }

            uint mode = GameMemory.Read<uint>(node + Offsets.EventFlagTreeNode.LocationMode);
            nint location = GameMemory.Read<nint>(node + Offsets.EventFlagTreeNode.Location);

            if (mode == KeptAtAddress)
                return location;

            if (mode == KeptInSharedBlocks)
            {
                return (nint)(GameMemory.Read<nint>(manager + Offsets.EventFlagManager.Blocks)
                    + (nint)location * GameMemory.Read<uint>(manager + Offsets.EventFlagManager.BlockSize));
            }

            return null; // a way of keeping the group we do not know
        }
        return null;
    }
}
