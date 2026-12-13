using System.Runtime.InteropServices;

namespace Nightclash.GameApi.Game;

/// <summary>
/// Keeps one hardware execute breakpoint (a debug register slot, DR1 to DR3) on every thread of the game. GameThreadService
/// owns DR0; the other slots are left alone. A thread that starts later gets it on the next Apply. Each user keeps its own
/// vectored exception handler that answers only for its own address.
/// Every Apply reads every thread again: a thread can lose the breakpoint after we set it (the game thread returning from an
/// exception handler gets back the debug registers it had when the exception was raised).
/// </summary>
internal static unsafe partial class DebugRegisters
{
    const uint ContextDebugRegisters = 0x00100010;
    const uint ThreadAccess = 0x0002 | 0x0008 | 0x0010 | 0x0040;
    const int ContextFlagsAt = 48, Dr0At = 72, Dr7At = 112;

    static readonly HashSet<uint>[] ArmedThreads = [[], [], [], []];

    /// <summary>
    /// Puts an execute breakpoint on `address` in `slot` (1 to 3) of every thread that does not have it. A thread whose slot
    /// holds another address is left alone (someone else uses it), unless `takeOver`: the caller owns the slot now and
    /// replaces whatever is there. Returns how many threads hold it; `lost` = how many had it at the last Apply and had lost
    /// it now.
    /// </summary>
    public static int Apply(int slot, nint address, out int lost, bool takeOver = false) => Update(slot, address, true, out lost, takeOver);

    public static void Remove(int slot, nint address) => Update(slot, address, false, out _, takeOver: false);

    static int Update(int slot, nint address, bool install, out int lost, bool takeOver)
    {
        if (slot is < 1 or > 3)
            throw new ArgumentOutOfRangeException(nameof(slot));

        lost = 0;
        uint own = GetCurrentThreadId();
        HashSet<uint> armed = ArmedThreads[slot];
        var live = new HashSet<uint>();
        byte* raw = stackalloc byte[1248 + 16];

        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        using var process = System.Diagnostics.Process.GetCurrentProcess();
        System.Diagnostics.ProcessThreadCollection threads = process.Threads;
        double listMs = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        foreach (System.Diagnostics.ProcessThread thread in threads)
        {
            uint id = (uint)thread.Id;
            live.Add(id);
            if (id == own)
                continue;

            nint handle = OpenThread(ThreadAccess, 0, id);
            if (handle == 0)
                continue;
            try
            {
                if (SuspendThread(handle) == uint.MaxValue)
                    continue;
                try
                {
                    byte* context = (byte*)(((nuint)raw + 15) & ~(nuint)15);
                    new Span<byte>(context, 1248).Clear();
                    *(uint*)(context + ContextFlagsAt) = ContextDebugRegisters;
                    if (GetThreadContext(handle, context) == 0)
                        continue;

                    ulong* drSlot = (ulong*)(context + Dr0At) + slot;
                    ulong dr7 = *(ulong*)(context + Dr7At);
                    bool enabled = (dr7 & (1ul << (slot * 2))) != 0;
                    if (!install)
                    {
                        if (enabled && *drSlot == (ulong)address && armed.Contains(id))
                        {
                            *(ulong*)(context + Dr7At) = dr7 & ~(1ul << (slot * 2));
                            *drSlot = 0;
                            if (SetThreadContext(handle, context) == 0)
                                continue;
                        }
                        armed.Remove(id);
                        continue;
                    }
                    if (enabled && *drSlot == (ulong)address)
                    {
                        armed.Add(id);
                        continue; // still ours
                    }
                    if (enabled && !takeOver)
                    {
                        armed.Remove(id);
                        continue; // another user's breakpoint
                    }
                    if (armed.Remove(id))
                        lost++;

                    *drSlot = (ulong)address;
                    // Local enable bit of the slot; its condition and length bits (16 + slot * 4) at 0 = execute.
                    *(ulong*)(context + Dr7At) = (dr7 & ~(0xFul << (16 + slot * 4))) | (1ul << (slot * 2));
                    if (SetThreadContext(handle, context) != 0)
                        armed.Add(id);
                }
                finally
                {
                    ResumeThread(handle);
                }
            }
            finally
            {
                CloseHandle(handle);
            }
        }

        armed.RemoveWhere(id => !live.Contains(id));

        // Each pass suspends every thread of the game in turn: what it costs, to judge the hitches it may cause.
        double totalMs = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        if (totalMs >= LogPassFromMs)
            Log.Info($"[PERF] debug register {slot} {(install ? "apply" : "remove")}: {live.Count} thread(s) in {totalMs:F1} ms (thread list {listMs:F1} ms)");
        return armed.Count;
    }

    /// <summary>
    /// A pass at least this long is logged.
    /// </summary>
    const double LogPassFromMs = 1;

    [LibraryImport("kernel32", SetLastError = true)] private static partial nint OpenThread(uint access, int inherit, uint id);
    [LibraryImport("kernel32")] private static partial uint SuspendThread(nint thread);
    [LibraryImport("kernel32")] private static partial uint ResumeThread(nint thread);
    [LibraryImport("kernel32", SetLastError = true)] private static partial int GetThreadContext(nint thread, void* context);
    [LibraryImport("kernel32", SetLastError = true)] private static partial int SetThreadContext(nint thread, void* context);
    [LibraryImport("kernel32")] private static partial int CloseHandle(nint handle);
    [LibraryImport("kernel32")] private static partial uint GetCurrentThreadId();
}
