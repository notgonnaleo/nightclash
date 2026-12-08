using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Nightclash.Mod.Game;

namespace Nightclash.Mod.Services;

/// <summary>
/// Runs jobs on the game's own thread. Some game functions (adding items, equipping) use the game thread's
/// own memory heap and crash when called from our ModThread, so they go through here.
/// How: while a job waits, a hardware execute breakpoint sits on the game's per-frame update; the game thread hits it,
/// our exception handler runs one job there, and the game carries on. ModThread calls UpdateThreadExecutionBreakpoints every tick.
/// </summary>
public static unsafe partial class GameThreadService
{
    private const uint ContextDebugRegisters = 0x00100010;
    private const uint ThreadAccess = 0x0002 | 0x0008 | 0x0010 | 0x0040;
    private static readonly ConcurrentQueue<Action> Jobs = new();
    private static nint frameAddress;
    private static nint handler;
    private static bool armed;
    private static readonly HashSet<uint> ArmedThreads = [];

    [LibraryImport("kernel32", SetLastError = true)] private static partial nint OpenThread(uint access, int inherit, uint id);
    [LibraryImport("kernel32")] private static partial uint SuspendThread(nint thread);
    [LibraryImport("kernel32")] private static partial uint ResumeThread(nint thread);
    [LibraryImport("kernel32", SetLastError = true)] private static partial int GetThreadContext(nint thread, void* context);
    [LibraryImport("kernel32", SetLastError = true)] private static partial int SetThreadContext(nint thread, void* context);
    [LibraryImport("kernel32")] private static partial int CloseHandle(nint handle);
    [LibraryImport("kernel32")] private static partial uint GetCurrentThreadId();
    [LibraryImport("kernel32")] private static partial nint AddVectoredExceptionHandler(uint first, delegate* unmanaged[Stdcall]<nint, int> callback);

    public static void Init(nint exeBase)
    {
        if (handler != 0) return;
        frameAddress = exeBase + Offsets.GameFunctions.FrameUpdate;
        handler = AddVectoredExceptionHandler(1, &OnException);
        if (handler == 0) throw new InvalidOperationException("Cannot install game-thread handler.");
    }

    public static void Enqueue(Action job) => Jobs.Enqueue(job);

    public static void CancelQueued()
    {
        while (Jobs.TryDequeue(out _)) { }
    }

    // The worker calls this to set up or remove breakpoints
    // depending on whether we have jobs waiting to run.
    public static void UpdateThreadExecutionBreakpoints()
    {
        // Do we have anything waiting to be executed?
        bool arm = !Jobs.IsEmpty;

        // If there's nothing to do and no breakpoints to clean up, leave.
        if (!arm && !armed) return;

        // Get the ID of the thread running this code.
        uint own = GetCurrentThreadId();

        // Get the process we're currently running inside.
        using var process = System.Diagnostics.Process.GetCurrentProcess();

        // Keep track of which threads are still alive.
        var liveThreads = new HashSet<uint>();

        // Reserve some memory to hold a thread's CPU state.
        // The extra bytes are there because Windows requires
        // this memory to be aligned in a specific way.
        byte* raw = stackalloc byte[1248 + 16];

        // Go through every thread running inside the process.
        foreach (System.Diagnostics.ProcessThread thread in process.Threads)
        {
            uint id = (uint)thread.Id;
            liveThreads.Add(id);

            // Don't mess with our own thread.
            // We would freeze ourselves.
            if (id == own) continue;

            // If we're cleaning up, only bother with threads
            // where we previously installed a breakpoint.
            if (!arm && !ArmedThreads.Contains(id)) continue;

            // Ask Windows for access to this thread.
            nint handle = OpenThread(ThreadAccess, 0, id);

            // If we couldn't access it, move on.
            if (handle == 0) continue;

            // Did we successfully change anything?
            bool changed = false;

            // Did something else take over our breakpoint?
            bool replaced = false;

            try
            {
                // Temporarily freeze the thread so we can mess
                // with its CPU registers.
                if (SuspendThread(handle) == uint.MaxValue) continue;

                try
                {
                    // Make sure our memory address is aligned
                    // the way Windows expects it to be.
                    byte* context = (byte*)(((nuint)raw + 15) & ~(nuint)15);

                    // Clear out any garbage sitting in that memory.
                    new Span<byte>(context, 1248).Clear();

                    // Tell Windows we only care about the CPU's
                    // breakpoint-related registers.
                    *(uint*)(context + 48) = ContextDebugRegisters;

                    // Ask Windows to fill our memory with those registers.
                    // If it fails, skip this thread.
                    if (GetThreadContext(handle, context) == 0) continue;

                    // DR7 tells us which breakpoints are enabled
                    // and how they behave.
                    ulong dr7 = *(ulong*)(context + 112);

                    // DR0 tells us what memory address the first
                    // hardware breakpoint is currently watching.
                    ulong current = *(ulong*)(context + 72);

                    if (arm)
                    {
                        // If someone else is already using this breakpoint
                        // slot for a different address, don't touch it.
                        if ((dr7 & 3) != 0 && current != (ulong)frameAddress)
                            continue;

                        // Tell the CPU which instruction we want to watch.
                        *(ulong*)(context + 72) = (ulong)frameAddress;

                        // Enable the breakpoint and tell the CPU to trigger
                        // it when the thread executes that instruction.
                        // Leave the other breakpoint slots alone.
                        *(ulong*)(context + 112) =
                            (dr7 & ~(0xful << 16)) | 1;
                    }
                    else
                    {
                        // We have no more jobs, so we want to remove
                        // the breakpoint we previously installed.

                        // If the address changed, something else probably
                        // took over this slot. Leave it alone.
                        if (current != (ulong)frameAddress)
                        {
                            replaced = true;
                            continue;
                        }

                        // Remove the address we were watching.
                        *(ulong*)(context + 72) = 0;

                        // Turn off our breakpoint without messing
                        // with the other breakpoint slots.
                        *(ulong*)(context + 112) = dr7 & ~3ul;
                    }

                    // Actually apply the changes to the thread.
                    // Until now, we've only been editing a copy
                    // of its CPU registers in memory.
                    changed = SetThreadContext(handle, context) != 0;
                }
                finally
                {
                    // Unfreeze the thread no matter what happened above.
                    // We don't want to accidentally leave it frozen.
                    ResumeThread(handle);
                }
            }
            finally
            {
                // We're done with this thread, so release its handle.
                CloseHandle(handle);

                // If we removed the breakpoint or someone else took
                // it over, stop keeping track of this thread.
                if (replaced || (changed && !arm))
                    ArmedThreads.Remove(id);

                // If we successfully installed a breakpoint,
                // remember this thread so we can clean it up later.
                else if (changed)
                    ArmedThreads.Add(id);
            }
        }

        // Forget about threads that no longer exist.
        ArmedThreads.RemoveWhere(id => !liveThreads.Contains(id));

        // Remember whether we still have any breakpoints installed.
        armed = ArmedThreads.Count != 0;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int OnException(nint pointers)
    {
        if (pointers == 0) return 0;
        nint record = *(nint*)pointers;
        byte* context = *(byte**)(pointers + IntPtr.Size);
        if (record == 0 || context == null || *(uint*)record != 0x80000004 || *(nint*)(context + 248) != frameAddress) return 0;
        *(uint*)(context + 68) |= 0x10000;
        if (Jobs.TryDequeue(out var job))
        {
            try { job(); }
            catch (Exception error) { Log.Error($"game-thread job failed: {error}"); }
        }
        return -1;
    }
}

