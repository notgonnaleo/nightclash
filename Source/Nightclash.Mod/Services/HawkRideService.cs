using System.Diagnostics;
using System.Runtime.InteropServices;
using Nightclash.Mod.Game;

namespace Nightclash.Mod.Services;

/// <summary>
/// Puts the local player on a hawk ride where they are (MEMORY_MAP §14). The player's action script (c0000.hks) asks the
/// engine its values with env(id), which ends in a function pointer kept in data (ScriptEnvironment.Switch). We swap that
/// pointer for EnvHook, which calls the game's own function and changes two answers for the local player only:
/// - 377 (GetBirdEventID): answered 1 (a tree hawk) once, so the script starts a tree-hawk ride;
/// - 384 (GetBirdPathEscapeTime, ms): held under 2000 while the ride holds, because a ride with no route makes the script
///   drop the player at 2000. After the hold the vanilla tree-hawk loop drops them; they can drop earlier with the vanilla
///   buttons (hold to descend, the other to disembark).
/// Nothing else changes: outside a ride the hook only passes answers through. The hook runs on the game thread, so it only
/// reads and writes plain fields (no log, no allocation, no lock).
/// </summary>
public static unsafe class HawkRideService
{
    const uint BirdEventId = 377;
    const uint BirdEscapeTimeId = 384;
    const int TreeHawk = 1;
    const int EscapeFall = 2000; // the tree-hawk loop drops the player at this escape time

    static nint originalSwitch;
    static volatile nint localCharacter; // the local player's character, the only one the hook changes
    static volatile int rideRequest; // the 377 answer to give once (0 = none)
    static volatile bool holdRide;
    static volatile int ridesStarted;
    static long holdUntil;
    static int ridesLogged;

    /// <summary>
    /// Starts a ride for the local player: the next time their script asks, it starts a tree-hawk ride that does not drop
    /// them for `holdSeconds`. False when the swap cannot be made (the log says why).
    /// </summary>
    public static bool RequestRide(nint exeBase, nint localPlayer, int holdSeconds)
    {
        if (!EnsureSwapped(exeBase))
            return false;

        localCharacter = localPlayer;
        holdUntil = Stopwatch.GetTimestamp() + holdSeconds * Stopwatch.Frequency;
        holdRide = true;
        rideRequest = TreeHawk;
        Log.Info($"[HAWK] ride asked for the local player, no drop for {holdSeconds} s");
        return true;
    }

    /// <summary>
    /// Every tick: ends the hold when its time is up and logs a ride the script started.
    /// </summary>
    public static void Update(nint localPlayer)
    {
        if (localPlayer != 0)
            localCharacter = localPlayer;

        int started = ridesStarted;
        if (started != ridesLogged)
        {
            ridesLogged = started;
            Log.Info("[HAWK] the script started the ride");
        }

        if (holdRide && Stopwatch.GetTimestamp() >= holdUntil)
        {
            holdRide = false;
            if (rideRequest != 0)
            {
                rideRequest = 0;
                Log.Info("[HAWK] the ride never started (the script did not ask in time): request dropped");
            }
            else
                Log.Info("[HAWK] ride hold over: the hawk drops the player");
        }
    }

    /// <summary>
    /// Swaps the env switch for EnvHook (once per environment object). Refuses when the slot holds anything but the game's
    /// own function (another build, or another mod swapped it).
    /// </summary>
    static bool EnsureSwapped(nint exeBase)
    {
        nint environment = GameMemory.Read<nint>(exeBase + Offsets.Executable.ScriptEnvironment);
        if (environment == 0)
        {
            Log.Info("[HAWK] no script environment yet: ride not possible");
            return false;
        }

        nint slot = environment + Offsets.ScriptEnvironment.Switch;
        nint hook = (nint)(delegate* unmanaged<uint, nint, nint, nint, ulong>)&EnvHook;
        nint gameSwitch = exeBase + Offsets.GameFunctions.ScriptEnvironmentSwitch;
        nint current = GameMemory.Read<nint>(slot);
        if (current == hook)
            return true;

        if (current != gameSwitch)
        {
            Log.Info($"[HAWK] not swapping: the env switch holds 0x{current:X}, not the game's exe+0x{Offsets.GameFunctions.ScriptEnvironmentSwitch:X}");
            return false;
        }

        // Set before the swap: the first call into the hook needs it. One atomic store, so a game thread sees the old or the
        // new pointer, never a mix.
        originalSwitch = gameSwitch;
        if (Interlocked.CompareExchange(ref *(nint*)slot, hook, gameSwitch) != gameSwitch)
        {
            Log.Info("[HAWK] the env switch changed while swapping: not swapped");
            return false;
        }

        Log.Info($"[HAWK] env switch swapped: environment 0x{environment:X}, exe+0x{Offsets.GameFunctions.ScriptEnvironmentSwitch:X} -> mod");
        return true;
    }

    [UnmanagedCallersOnly]
    static ulong EnvHook(uint id, nint luaState, nint character, nint r9)
    {
        ulong answer = ((delegate* unmanaged<uint, nint, nint, nint, ulong>)originalSwitch)(id, luaState, character, r9);
        if (character == 0 || character != localCharacter)
            return answer;

        if (id == BirdEventId && rideRequest != 0)
        {
            int ride = rideRequest;
            rideRequest = 0;
            ridesStarted++;
            return (uint)ride;
        }

        // The script keeps only the low 32 bits of the answer.
        if (id == BirdEscapeTimeId && holdRide && (int)(uint)answer >= EscapeFall)
            return EscapeFall - 1;

        return answer;
    }
}
