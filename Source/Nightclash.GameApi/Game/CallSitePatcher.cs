using System.Runtime.InteropServices;

namespace Nightclash.GameApi.Game;

/// <summary>
/// Points a call instruction of the game (E8 rel32) at our own function. A rel32 call only reaches 2 GB, so it goes through
/// a trampoline ("mov rax, our function; jmp rax") in a page we allocate near the exe. Only the 4 displacement bytes of the
/// call change, in one store, so a game thread running the call sees the old or the new target, never a mix.
/// </summary>
internal static unsafe partial class CallSitePatcher
{
    const int TrampolineSize = 16;
    const int PageSize = 0x1000;

    static nint page;
    static int usedTrampolines;

    /// <summary>
    /// Writes `code` over the game's code at `site` (at most 8 bytes, one store each). The caller checks what is there first.
    /// </summary>
    public static void WriteCode(nint site, ReadOnlySpan<byte> code)
    {
        if (code.Length is 0 or > 8)
            throw new ArgumentException("1 to 8 bytes", nameof(code));
        if (!VirtualProtect(site, (nuint)code.Length, PageExecuteReadWrite, out uint oldProtection))
            throw new InvalidOperationException($"VirtualProtect failed, error {Marshal.GetLastPInvokeError()}");
        for (int index = 0; index < code.Length; index++)
            *(byte*)(site + index) = code[index];
        VirtualProtect(site, (nuint)code.Length, oldProtection, out _);
        FlushInstructionCache(GetCurrentProcess(), site, (nuint)code.Length);
    }

    /// <summary>
    /// Makes the call at `site` go to `hook` instead of `callee`. Nothing is changed when the site does not hold a call to
    /// `callee` (another game version, or another mod patched it): that throws.
    /// </summary>
    public static void Redirect(nint site, nint callee, nint hook) => Redirect(site, callee, hook, []);

    /// <summary>
    /// Redirect, with `prefix` (at most 4 bytes of x64 code) run first in the trampoline: e.g. "mov rdx, rbx" (48 89 DA) hands
    /// the hook a register of the caller as its second argument. The prefix must touch only registers the callee does not read.
    /// </summary>
    public static void Redirect(nint site, nint callee, nint hook, ReadOnlySpan<byte> prefix)
    {
        if (GameMemory.Read<byte>(site) != 0xE8 || GameMemory.Read<int>(site + 1) != Displacement(site, callee))
            throw new InvalidOperationException($"exe+0x{site - GameMemory.ExeBase:X} is not a call to exe+0x{callee - GameMemory.ExeBase:X} (another game version or another mod?)");
        if (prefix.Length > TrampolineSize - 12)
            throw new ArgumentException("the prefix does not fit in a trampoline", nameof(prefix));

        if (page == 0)
            page = AllocateNear();
        if ((usedTrampolines + 1) * TrampolineSize > PageSize)
            throw new InvalidOperationException("no room left for another trampoline");

        // [prefix]; mov rax, imm64 (48 B8 + 8 bytes); jmp rax (FF E0)
        nint trampoline = page + usedTrampolines++ * TrampolineSize;
        byte* code = (byte*)trampoline;
        prefix.CopyTo(new Span<byte>(code, prefix.Length));
        code += prefix.Length;
        code[0] = 0x48;
        code[1] = 0xB8;
        *(long*)(code + 2) = hook;
        code[10] = 0xFF;
        code[11] = 0xE0;

        if (!VirtualProtect(site, 5, PageExecuteReadWrite, out uint oldProtection))
            throw new InvalidOperationException($"VirtualProtect failed, error {Marshal.GetLastPInvokeError()}");
        *(int*)(site + 1) = Displacement(site, trampoline);
        VirtualProtect(site, 5, oldProtection, out _);
        FlushInstructionCache(GetCurrentProcess(), site, 5);
    }

    /// <summary>
    /// Replaces the instruction(s) at `site` (exactly `expected`, at least 5 bytes, at most 8) with a jump to `code`, which is
    /// copied into its own page near the exe together with `dataSize` zeroed bytes; the remaining replaced bytes become NOPs.
    /// The data block's address is written into the copy at `dataPointerAt` (8 bytes) before the jump goes in. The new bytes
    /// go in with one 8-byte store. `code` must end by jumping back itself. Returns (code copy, data block).
    /// Throws, changing nothing, when the site does not hold `expected` (another game version or another mod).
    /// </summary>
    public static (nint Code, nint Data) Detour(nint site, ReadOnlySpan<byte> expected, ReadOnlySpan<byte> code, int dataSize, int dataPointerAt)
    {
        if (expected.Length is < 5 or > 8)
            throw new ArgumentException("a detour replaces 5 to 8 bytes", nameof(expected));
        for (int index = 0; index < expected.Length; index++)
            if (GameMemory.Read<byte>(site + index) != expected[index])
                throw new InvalidOperationException($"exe+0x{site - GameMemory.ExeBase:X} does not hold the expected code (another game version or another mod?)");
        const int DataAt = 0x800;
        if (code.Length > DataAt || DataAt + dataSize > PageSize)
            throw new ArgumentException("the detour does not fit in one page");

        nint copy = AllocateNear();
        code.CopyTo(new Span<byte>((void*)copy, code.Length));
        new Span<byte>((void*)(copy + DataAt), dataSize).Clear();
        *(nint*)(copy + dataPointerAt) = copy + DataAt;
        FlushInstructionCache(GetCurrentProcess(), copy, (nuint)code.Length);

        // jmp rel32 to the copy, NOPs over the rest, the bytes after the replaced ones kept: one 8-byte store.
        Span<byte> patch = stackalloc byte[8];
        for (int index = 0; index < 8; index++)
            patch[index] = GameMemory.Read<byte>(site + index);
        patch[0] = 0xE9;
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(patch[1..], Displacement(site, copy));
        for (int index = 5; index < expected.Length; index++)
            patch[index] = 0x90;

        if (!VirtualProtect(site, 8, PageExecuteReadWrite, out uint oldProtection))
            throw new InvalidOperationException($"VirtualProtect failed, error {Marshal.GetLastPInvokeError()}");
        *(ulong*)site = System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(patch);
        VirtualProtect(site, 8, oldProtection, out _);
        FlushInstructionCache(GetCurrentProcess(), site, 8);
        return (copy, copy + DataAt);
    }

    /// <summary>
    /// The rel32 of a 5-byte call at `site` that lands on `destination`.
    /// </summary>
    static int Displacement(nint site, nint destination)
    {
        long distance = (long)destination - ((long)site + 5);
        if (distance is < int.MinValue or > int.MaxValue)
            throw new InvalidOperationException("the destination is farther than a rel32 call reaches");
        return (int)distance;
    }

    /// <summary>
    /// One executable page within reach of the exe's calls, tried in 64 KiB steps below the exe and above its image.
    /// </summary>
    static nint AllocateNear()
    {
        const long Step = 0x10000, ImageSpan = 0x8000000, Reach = 0x60000000;
        for (long offset = Step; offset < Reach; offset += Step)
        {
            foreach (long hint in new[] { (long)GameMemory.ExeBase - offset, (long)GameMemory.ExeBase + ImageSpan + offset })
            {
                nint allocated = VirtualAlloc((nint)hint, PageSize, MemReserve | MemCommit, PageExecuteReadWrite);
                if (allocated != 0)
                    return allocated;
            }
        }
        throw new InvalidOperationException("no free page near the exe for the trampolines");
    }

    const uint MemCommit = 0x1000, MemReserve = 0x2000, PageExecuteReadWrite = 0x40;

    [LibraryImport("kernel32", SetLastError = true)]
    private static partial nint VirtualAlloc(nint address, nuint size, uint allocationType, uint protection);

    [LibraryImport("kernel32", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool VirtualProtect(nint address, nuint size, uint newProtection, out uint oldProtection);

    [LibraryImport("kernel32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool FlushInstructionCache(nint process, nint address, nuint size);

    [LibraryImport("kernel32")]
    private static partial nint GetCurrentProcess();
}
