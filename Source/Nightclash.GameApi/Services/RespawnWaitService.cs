using System.Runtime.InteropServices;
using Nightclash.GameApi.Game;

namespace Nightclash.GameApi.Services;

/// <summary>
/// Cuts the game's two waits at the end of a death respawn (MEMORY_MAP §17). After the game has put the player back and
/// refilled their HP it keeps the character still (no script, no gravity) until no file is loading (ResLoadEnd) and then the
/// whole world around them is ready (StableAllEnd): usually 2-4 s, over 30 s at some places by the coast. While Cut is on
/// both are answered "done", so the game goes straight to its own next step: it lets the player go, gives the controls back and
/// fades its own black screen out.
/// For a player who leaves on a hawk only: they are in the air while the ground loads. Only the death respawn uses these two
/// waits (the game's only callers of them).
/// How: the game's calls that ask "done?" (Offsets.CallSites) are pointed at our functions, which ask the game and change the
/// answer. They run on a game thread, so they only touch plain fields; nothing is logged there.
/// </summary>
public static unsafe class RespawnWaitService
{
    static bool hooked;
    static volatile bool cut;
    static volatile int busyQueues; // bit per file queue that was still loading when its wait was cut
    static volatile bool worldNotReady;
    static delegate* unmanaged<nint, uint, byte> fileQueueIdle;
    static delegate* unmanaged<nint, byte, byte> worldReady;

    /// <summary>
    /// Startup. Throws when the game's code is not the one we know (the waits then stay as they are).
    /// </summary>
    public static void Init()
    {
        if (hooked)
            return;

        nint fileQueueIdleAddress = GameMemory.ExeBase + Offsets.GameFunctions.FileQueueIdle;
        nint worldReadyAddress = GameMemory.ExeBase + Offsets.GameFunctions.WorldReady;
        fileQueueIdle = (delegate* unmanaged<nint, uint, byte>)fileQueueIdleAddress;
        worldReady = (delegate* unmanaged<nint, byte, byte>)worldReadyAddress;
        CallSitePatcher.Redirect(GameMemory.ExeBase + Offsets.CallSites.RespawnFileWait, fileQueueIdleAddress,
            (nint)(delegate* unmanaged<nint, uint, byte>)&OnFileQueueIdle);
        CallSitePatcher.Redirect(GameMemory.ExeBase + Offsets.CallSites.RespawnWorldWait, worldReadyAddress,
            (nint)(delegate* unmanaged<nint, byte, byte>)&OnWorldReady);
        hooked = true;
        Log.Info("[RESPAWN] the game's respawn waits can be cut");
    }

    /// <summary>
    /// The respawn in progress does not wait (its waits start 0.5 s after the HP is back).
    /// </summary>
    public static void Cut()
    {
        busyQueues = 0;
        worldNotReady = false;
        cut = true;
        if (!hooked)
            Log.Error("[RESPAWN] the game's waits cannot be cut (not hooked): the player stays still until the game is done loading");
    }

    /// <summary>
    /// The next respawn waits as the game does.
    /// </summary>
    public static void Restore() => cut = false;

    /// <summary>
    /// What the game would still have waited for, for the log.
    /// </summary>
    public static string DescribeCut() =>
        $"file queues still loading 0x{busyQueues:X}, world {(worldNotReady ? "not ready yet" : "ready")}";

    [UnmanagedCallersOnly]
    static byte OnFileQueueIdle(nint files, uint queue)
    {
        byte idle = fileQueueIdle(files, queue);
        if (idle != 0 || !cut)
            return idle;
        busyQueues |= 1 << (int)queue;
        return 1;
    }

    [UnmanagedCallersOnly]
    static byte OnWorldReady(nint world, byte partial)
    {
        byte ready = worldReady(world, partial);
        if (ready != 0 || !cut)
            return ready;
        worldNotReady = true;
        return 1;
    }
}
