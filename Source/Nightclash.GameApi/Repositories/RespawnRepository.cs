using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Nightclash.GameApi.Game;

namespace Nightclash.GameApi.Repositories;

/// <summary>
/// What the game lets us change about the local player's comeback after a death (MEMORY_MAP §17). The comeback is a chain
/// of timed steps: the fade, "begin respawn", the respawn itself, then two waits while the game loads, then the release.
///
/// Keeping the player dead: the chain's first step (GameFunctions.RespawnSequenceStart) queues everything after it. While
/// the player is kept dead, a hardware breakpoint on that step returns at once, so nothing after it is queued and the player
/// stays dead (Rust build M5-9). No game code is patched.
///
/// Skipping the loading waits: after the game has put the player back and refilled their HP it keeps the character still
/// (no script, no gravity) until no file is loading (ResLoadEnd) and then the whole world around them is ready
/// (StableAllEnd): usually 2-4 s, over 30 s at some places by the coast. While the waits are skipped both are answered
/// "done", so the game goes straight to its own next step: it lets the player go, gives the controls back and fades its own
/// black screen out. Meant for a player who leaves on a hawk: they are in the air while the ground loads. Only the death
/// respawn uses these two waits (the game's only callers of them). The game's calls that ask "done?" (Offsets.CallSites) are
/// pointed at our functions, which ask the game and change the answer. They run on a game thread, so they only touch plain
/// fields; nothing is logged there.
/// </summary>
public static unsafe class RespawnRepository
{
    // Keeping the player dead.
    private static nint stepAddress; // the comeback's first step, 0 = the breakpoint handler is not installed
    private static volatile bool keepDead;
    private static int stoppedRespawns;
    private static int stoppedRespawnsLogged;
    private static long lastArmedMs;
    private static bool breakpointInstallFailed;

    // Skipping the loading waits.
    private static bool waitPatchesInstalled;
    private static volatile bool skipWaits;
    private static volatile int fileQueuesStillLoading; // bit per file queue that was still loading when its wait was skipped
    private static volatile bool worldNotReady;
    private static delegate* unmanaged<nint, uint, byte> filesLoaded;
    private static delegate* unmanaged<nint, byte, byte> worldReady;

    /// <summary>
    /// From now on the local player stays dead: the game never brings them back. Call KeepBreakpointArmed every tick while
    /// it lasts. False when this cannot work on this build.
    /// </summary>
    public static bool KeepPlayerDead()
    {
        if (!InstallBreakpointHandler())
            return false;
        if (!keepDead)
            Log.Info("[DEATH-HOLD] on: the local player stays dead");
        keepDead = true;
        lastArmedMs = 0;
        return true;
    }

    /// <summary>
    /// The game brings a dead local player back as usual again.
    /// </summary>
    public static void LetPlayerRespawn()
    {
        if (keepDead)
            Log.Info("[DEATH-HOLD] off");
        keepDead = false;
        lastArmedMs = 0;
    }

    /// <summary>
    /// How many times the comeback was stopped since the game started (once it was, the body is hidden from the others).
    /// </summary>
    public static int GetStoppedRespawnCount() => Volatile.Read(ref stoppedRespawns);

    /// <summary>
    /// Every tick: while the player is kept dead, puts the breakpoint back on every game thread (the threads lose it), and
    /// logs each stopped comeback.
    /// </summary>
    public static void KeepBreakpointArmed()
    {
        // GameThread has DR0, CommenceService DR1; DR2/DR3 are also used by the arena-trace diagnostics, only when its
        // file is present.
        const int DebugRegisterSlot = 2;
        const int ReArmEveryMs = 2000;

        if (stoppedRespawns != stoppedRespawnsLogged)
        {
            stoppedRespawnsLogged = stoppedRespawns;
            Log.Info($"[DEATH-HOLD] the comeback was stopped ({stoppedRespawns} so far)");
        }

        if (!keepDead || stepAddress == 0)
            return;

        long now = Environment.TickCount64;
        if (now - lastArmedMs < ReArmEveryMs)
            return;
        lastArmedMs = now;
        int threads = DebugRegisters.Apply(DebugRegisterSlot, stepAddress, out _, takeOver: true);
        if (threads == 0)
            Log.Error("[DEATH-HOLD] no thread holds the breakpoint (slot taken?): the player may come back");
    }

    /// <summary>
    /// At startup: points the game's two "done loading?" calls of the respawn at ours. Throws when the game's code is not the
    /// one we know (the waits then stay as they are).
    /// </summary>
    public static void InstallWaitPatches()
    {
        if (waitPatchesInstalled)
            return;

        nint filesLoadedAddress = GameMemory.ExeBase + Offsets.GameFunctions.FileQueueIdle;
        nint worldReadyAddress = GameMemory.ExeBase + Offsets.GameFunctions.WorldReady;
        filesLoaded = (delegate* unmanaged<nint, uint, byte>)filesLoadedAddress;
        worldReady = (delegate* unmanaged<nint, byte, byte>)worldReadyAddress;
        CallSitePatcher.Redirect(GameMemory.ExeBase + Offsets.CallSites.RespawnFileWait, filesLoadedAddress,
            (nint)(delegate* unmanaged<nint, uint, byte>)&OnGameAsksFilesLoaded);
        CallSitePatcher.Redirect(GameMemory.ExeBase + Offsets.CallSites.RespawnWorldWait, worldReadyAddress,
            (nint)(delegate* unmanaged<nint, byte, byte>)&OnGameAsksWorldReady);
        waitPatchesInstalled = true;
        Log.Info("[RESPAWN] the game's respawn waits can be cut");
    }

    /// <summary>
    /// The respawn in progress does not wait for the loading (its waits start 0.5 s after the HP is back).
    /// </summary>
    public static void SkipLoadingWaits()
    {
        fileQueuesStillLoading = 0;
        worldNotReady = false;
        skipWaits = true;
        if (!waitPatchesInstalled)
            Log.Error("[RESPAWN] the game's waits cannot be cut (not hooked): the player stays still until the game is done loading");
    }

    /// <summary>
    /// The next respawn waits for the loading as the game does.
    /// </summary>
    public static void WaitForLoadingAgain() => skipWaits = false;

    /// <summary>
    /// What the game would still have waited for when its waits were skipped, for the log.
    /// </summary>
    public static string DescribeSkippedWaits() =>
        $"file queues still loading 0x{fileQueuesStillLoading:X}, world {(worldNotReady ? "not ready yet" : "ready")}";

    /// <summary>
    /// Installs the handler that answers the breakpoint, the first time. False when the comeback's first step is not the code
    /// we know.
    /// </summary>
    private static bool InstallBreakpointHandler()
    {
        // The step's first bytes on game 1.03.3 (mov [rsp+8],rbx; mov ...): another build moves it and nothing is installed.
        byte[] signature = [0x48, 0x89, 0x5C, 0x24, 0x08, 0x48];

        if (stepAddress != 0)
            return true;
        if (breakpointInstallFailed)
            return false;

        nint address = GameMemory.ExeBase + Offsets.GameFunctions.RespawnSequenceStart;
        for (int index = 0; index < signature.Length; index++)
        {
            if (GameMemory.Read<byte>(address + index) != signature[index])
            {
                breakpointInstallFailed = true;
                Log.Error("[DEATH-HOLD] the respawn step's bytes do not match this game build: no hold");
                return false;
            }
        }

        try
        {
            BreakpointExceptionHandler.Install(address, &OnRespawnStepReached);
        }
        catch (Exception error)
        {
            breakpointInstallFailed = true;
            Log.Error($"[DEATH-HOLD] cannot install the handler: {error.Message}");
            return false;
        }

        stepAddress = address;
        return true;
    }

    /// <summary>
    /// The game reached the comeback's first step (on a game thread). Kept dead: the step returns at once and the comeback
    /// stops there. Otherwise the step runs as usual.
    /// </summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int OnRespawnStepReached(nint pointers)
    {
        if (pointers == 0)
            return 0;
        nint record = *(nint*)pointers;
        byte* context = *(byte**)(pointers + IntPtr.Size);
        if (record == 0 || context == null || *(uint*)record != ThreadContext.SingleStep || stepAddress == 0 || *(nint*)(context + ThreadContext.Rip) != stepAddress)
            return 0; // not ours

        if (keepDead)
        {
            // Return from the step at once (a "ret": the return address is on top of the stack). The step is void.
            nint* stack = *(nint**)(context + ThreadContext.Rsp);
            *(nint*)(context + ThreadContext.Rip) = *stack;
            *(nint*)(context + ThreadContext.Rsp) = (nint)(stack + 1);
            Interlocked.Increment(ref stoppedRespawns);
            return -1; // EXCEPTION_CONTINUE_EXECUTION
        }

        *(uint*)(context + ThreadContext.EFlags) |= ThreadContext.ResumeFlag; // run the step as usual
        return -1;
    }

    /// <summary>
    /// The respawn asks whether one file queue is done loading (game thread). While the waits are skipped the answer is
    /// always "done", and a queue that was not is remembered for the log.
    /// </summary>
    [UnmanagedCallersOnly]
    private static byte OnGameAsksFilesLoaded(nint files, uint queue)
    {
        byte idle = filesLoaded(files, queue);
        if (idle != 0 || !skipWaits)
            return idle;
        fileQueuesStillLoading |= 1 << (int)queue;
        return 1;
    }

    /// <summary>
    /// The respawn asks whether the world around the player is ready (game thread). While the waits are skipped the answer is
    /// always "ready", and a world that was not is remembered for the log.
    /// </summary>
    [UnmanagedCallersOnly]
    private static byte OnGameAsksWorldReady(nint world, byte partial)
    {
        byte ready = worldReady(world, partial);
        if (ready != 0 || !skipWaits)
            return ready;
        worldNotReady = true;
        return 1;
    }
}
