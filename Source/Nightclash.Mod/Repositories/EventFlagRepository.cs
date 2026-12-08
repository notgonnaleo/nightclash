using Nightclash.Mod.Game;

namespace Nightclash.Mod.Repositories;

// I very important note, I haven't mastered yet how event & flags works I know this repository basically
// abstracts most of the work needed but in case we get into an ugly bug or something then we will need 
// to deep dive in understanding how the game works with it.
public static class EventFlagRepository
{
    // We can only write flags for (10007000 to 10007999) because they are free-slots. Any write on 
    // a slot that's not on that window can cause game-crashes or any weird unintended behavior.
    const uint ModFlagGroup = 10007;

    /// <summary>
    /// Find the flag byte we want to manipulate or read
    /// </summary>
    /// <param name="exeBase"></param>
    /// <param name="flag"></param>
    /// <returns></returns>
    /// <exception cref="InvalidOperationException"></exception>
    // TODO: I don't like tuple at all so maybe a class later for this method return could be better.
    static (nint Address, byte Mask) Locate(nint exeBase, uint flag)
    {
        nint manager = GameMemory.Read<nint>(exeBase + Offsets.Executable.EventFlagManager);
        if (manager == 0)
            throw new InvalidOperationException("Event flags not ready (title screen or loading)");

        uint divisor = GameMemory.Read<uint>(manager + Offsets.EventFlagManager.Divisor);
        uint group = flag / divisor; // 10007500 / 1000 = 10007
        uint position = flag % divisor; // 10007500 % 1000 = 500

        nint block = FindBlock(manager, group);
        return (block + (int)(position / 8), (byte)(1 << (7 - (int)(position % 8))));
    }

    /// <summary>
    /// Access the flag memory block
    /// </summary>
    /// <param name="manager"></param>
    /// <param name="group"></param>
    /// <returns></returns>
    /// <exception cref="InvalidOperationException"></exception>
    static nint FindBlock(nint manager, uint group)
    {
        nint head = GameMemory.Read<nint>(manager + Offsets.EventFlagManager.TreeHead);
        nint node = GameMemory.Read<nint>(head + Offsets.EventFlagTreeNode.Parent);

        for (int depth = 0; depth < 64 && node != head; depth++)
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

            if (mode == 2)
                return location;

            if (mode == 1)
            {
                return (nint)(GameMemory.Read<nint>(manager + Offsets.EventFlagManager.Blocks)
                    + (nint)location * GameMemory.Read<uint>(manager + Offsets.EventFlagManager.BlockSize));
            }

            throw new InvalidOperationException($"flag group {group}: unknown location mode {mode}");
        }
        throw new InvalidOperationException($"flag group {group} has no storage");
    }

    public static bool IsOn(nint exeBase, uint flag)
    {
        (nint address, byte mask) = Locate(exeBase, flag);
        return (GameMemory.Read<byte>(address) & mask) != 0;
    }

    public static void Set(nint exeBase, uint flag, bool on)
    {
        if (flag / 1000 != ModFlagGroup)
            throw new ArgumentOutOfRangeException(nameof(flag), $"{flag} is not one of our flags (10007xxx)");

        (nint address, byte mask) = Locate(exeBase, flag);
        byte value = GameMemory.Read<byte>(address);
        
        // Only this flag's bit changes; the other 7 bits of the byte are other flags.
        byte updated = on ? (byte)(value | mask) : (byte)(value & ~mask);
        if (updated != value)
            GameMemory.Write(address, updated);
    }
}