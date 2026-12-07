using System.Runtime.InteropServices;

namespace Nightclash.Mod;

// TOOD: refactor this to make it more readable so we understand wtf is going on
// NR 1.03.3 event-flag manager. Failed reads are treated as unavailable during loads.
internal static unsafe partial class EventFlags
{
    private const int ManagerRva = 0x3c115a8;
    [LibraryImport("kernel32", SetLastError = true)]
    private static partial int ReadProcessMemory(nint process, nint address, void* buffer, nuint size, out nuint read);
    [LibraryImport("kernel32", SetLastError = true)]
    private static partial int WriteProcessMemory(nint process, nint address, void* buffer, nuint size, out nuint written);
    [LibraryImport("kernel32")]
    private static partial nint GetCurrentProcess();

    internal static T Read<T>(nint address) where T : unmanaged
    {
        if (!TryRead(address, out T value))
            throw new InvalidOperationException("Game memory is unavailable.");
        return value;
    }

    internal static bool TryRead<T>(nint address, out T value) where T : unmanaged
    {
        T buffer = default;
        if (address != 0 && ReadProcessMemory(GetCurrentProcess(), address, &buffer, (nuint)sizeof(T), out nuint count) != 0 && count == (nuint)sizeof(T))
        {
            value = buffer;
            return true;
        }
        value = default;
        return false;
    }

    internal static void Write<T>(nint address, T value) where T : unmanaged
    {
        if (address == 0 || WriteProcessMemory(GetCurrentProcess(), address, &value, (nuint)sizeof(T), out nuint written) == 0 || written != (nuint)sizeof(T))
            throw new InvalidOperationException("Cannot write game memory.");
    }

    private static (nint Address, byte Mask) Locate(nint gameBase, uint flag)
    {
        nint manager = Read<nint>(gameBase + ManagerRva);
        uint divisor = Read<uint>(manager + 0x1c);
        uint size = Read<uint>(manager + 0x20);
        uint count = Read<uint>(manager + 0x24);
        nint blocks = Read<nint>(manager + 0x28);
        nint head = Read<nint>(manager + 0x38);
        ulong nodes = Read<ulong>(manager + 0x40);
        if (divisor is < 100 or > 100000 || size < (divisor + 7) / 8 || size > 4096 || count is 0 or > 1000000 || nodes is 0 or > 1000000 || Read<byte>(head + 0x19) != 1)
            throw new InvalidOperationException("Invalid event flag manager layout.");
        uint group = flag / divisor;
        nint node = Read<nint>(head + 8);
        for (int depth = 0; depth < 128 && node != head; depth++)
        {
            if (Read<byte>(node + 0x19) != 0) break;
            uint key = Read<uint>(node + 0x20);
            if (key != group)
            {
                node = Read<nint>(node + (group < key ? 0 : 0x10));
                continue;
            }
            uint mode = Read<uint>(node + 0x28);
            ulong location = Read<ulong>(node + 0x30);
            nint block = mode switch
            {
                1 when (uint)location < count => checked(blocks + (int)((uint)location * size)),
                2 => (nint)location,
                _ => throw new InvalidOperationException("Invalid flag block.")
            };
            uint offset = flag % divisor;
            return (block + (int)(offset / 8), (byte)(1 << (7 - (int)(offset % 8))));
        }
        throw new InvalidOperationException("Flag group unavailable.");
    }

    public static bool Get(nint gameBase, uint flag)
    {
        var (address, mask) = Locate(gameBase, flag);
        return (Read<byte>(address) & mask) != 0;
    }

    public static void Set(nint gameBase, uint flag, bool enabled)
    {
        if (flag is < 10007000 or > 10007999) throw new ArgumentOutOfRangeException(nameof(flag));
        var (address, mask) = Locate(gameBase, flag);
        byte value = Read<byte>(address);
        byte updated = enabled ? (byte)(value | mask) : (byte)(value & ~mask);
        if (updated != value && (WriteProcessMemory(GetCurrentProcess(), address, &updated, 1, out nuint written) == 0 || written != 1))
            throw new InvalidOperationException("Cannot write event flag.");
    }
}
