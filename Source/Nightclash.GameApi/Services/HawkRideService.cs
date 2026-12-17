using System.Diagnostics;
using System.Runtime.InteropServices;
using Nightclash.GameApi.Game;
using Nightclash.GameApi.Models;
using Nightclash.GameApi.Repositories;

namespace Nightclash.GameApi.Services;

/// <summary>
/// The local player's hawk rides (MEMORY_MAP §14). The player's action script (c0000.hks) asks the engine its values with
/// env(id), which ends in a function pointer kept in data (ScriptEnvironment.Switch). We swap that pointer for EnvHook, which
/// calls the game's own function and changes a few answers, for the local player only. Two uses:
///
/// Hawk crossing (Battle Royale start, Rust HAWK-2): every start route flies the one crossing line (Nightclash.Tools
/// HawkRoutePatch). While Crossing is on:
/// - 377 (GetBirdEventID) 4 (start hawk) is answered 1 (tree hawk), so the tree-hawk loop runs: it has the exits (hold the
///   action button to descend, the other to disembark) and the steering; its start animation is cut (339 IsAnimEnd answered
///   TRUE for SkipWindowMs);
/// - cruise: 394 (GetBirdMovementDirectionTime) is answered 0, so the script sees no stick and the hawk holds the route;
/// - dive: once the real 394 reaches DiveHold (the stick held in any direction), 394 passes through (the vanilla off-route
///   descent, steerable) and 384 (GetBirdPathEscapeTime, ms; the tree loop drops the player at 2000) is held under 2000 for
///   DiveMs; during the dive GetSpEffectID(99230) (env 1116) answers TRUE to the speed check, so the hawk flies at x1.3 (the
///   script asks that id twice a frame, speed then "exits off?", so TRUE and the game's own answer alternate).
/// A tree ride the game starts itself (a Spectral Hawk Tree) stays vanilla.
///
/// Respawn ride (RequestRide): 377 answered 1 once, so a tree-hawk ride starts where the player is, and 384 held under 2000
/// for the hold time. A ride with no route never reaches 2000 by itself (the logs show it flying on for 30 s and more after the
/// hold), so when the hold ends, or when DropNow is called, the tree loop's exits are used for DropMs (TECHNICAL_NOTES §4b):
/// 384 answered 2000 ("off the route") = the game's "Descend", a glide; or, with letGo, 377 answered 2 ("the route ended") = its
/// "Disembark", a plain fall without damage. Only the loop has these exits, and it starts about 5.5 s after the ride, with
/// the end of the takeoff animation: a drop before that ends the animation first (339 IsAnimEnd answered TRUE).
///
/// Outside these the hook only passes answers through. It runs on the game thread, so it only reads and writes plain fields
/// (no log, no allocation, no lock); Update logs.
/// </summary>
public static unsafe partial class HawkRideService
{
    const uint BirdDirectionTimeId = 394;
    const uint GetSpEffectId = 1116;
    const int HawkSpeedSpEffect = 99230;
    const int StartHawk = 4;

    /// <summary>
    /// The real 394 value (the game counts about 1600 a second of holding the stick) that starts the dive, and its length.
    /// </summary>
    const int DiveHold = 400;
    const int DiveMs = 7000;

    enum Phase { None, Cruise, Dive, DiveOver }

    static nint originalSwitch;
    static nint luaToInteger;
    static volatile nint localCharacter; // the human rider, independent of match players
    static volatile bool crossing;
    static volatile int phase;
    static volatile bool skipAnimation;
    static volatile bool boostParity;
    static volatile int diveTrigger;
    static volatile int crossingsStarted;
    static volatile int nativeTreeRides;
    static volatile int rideRequest; // the 377 answer to give once (0 = none)
    static volatile bool holdRide;
    static volatile int ridesStarted;
    static volatile bool dropNow;
    static volatile bool letGo; // the drop is "Disembark" (a fall), not "Descend" (a glide)
    static volatile bool takingOff; // an asked ride started and its loop has not run yet
    static volatile bool dropTaken; // the loop got the answer that drops the player
    static long holdTicks;
    static long holdUntil;
    static long dropUntil;
    static string? dropReason;
    static int ridesLogged, crossingsLogged, nativeLogged;
    static int phaseLogged;
    static long? skipSince, diveSince;
    static string? lastRefusal;

    /// <summary>
    /// How many asked rides the script has started so far (a caller compares it with the count it saw before asking).
    /// </summary>
    public static int RidesStarted => ridesStarted;

    static volatile bool crossingStarted;
    public static bool CrossingStarted => crossing && crossingStarted;
    internal static bool CanMount => crossing && originalSwitch != 0;

    /// <summary>
    /// An asked ride is waiting for the script, holding, or being dropped: the local player may still be on that hawk.
    /// </summary>
    public static bool RideHeld => rideRequest != 0 || holdRide;

    /// <summary>
    /// Makes the hawk drop the local player now (ends the hold), also during its takeoff: they glide down, about 50 m onwards,
    /// or with letGo they leave the hawk and fall. Harmless when they are not on a hawk (the script only asks during a ride).
    /// </summary>
    public static void DropNow(string why, bool letGo = false)
    {
        holdRide = false;
        rideRequest = 0;
        HawkRideService.letGo = letGo;
        dropTaken = false;
        dropUntil = Stopwatch.GetTimestamp() + DropMs * Stopwatch.Frequency / 1000;
        dropReason = why;
        dropNow = true;
        Log.Info($"[HAWK] dropping the local player ({(letGo ? "let go" : "glide")}{(takingOff ? ", takeoff cut" : "")}): {why}");
    }

    /// <summary>
    /// Starts a ride for the local player: the next time their script asks, it starts a tree-hawk ride that does not drop
    /// them for `holdSeconds` (counted from the ride's start). The script asks in every frame it runs, but the game keeps a
    /// respawned character still for seconds, so the request waits until it is answered or taken back (CancelRequest).
    /// False when the swap cannot be made (the log says why).
    /// </summary>
    public static bool RequestRide(LocalPlayer localPlayer, int holdSeconds)
    {
        if (!EnsureSwapped())
            return false;

        localCharacter = localPlayer.Address;
        holdTicks = holdSeconds * Stopwatch.Frequency;
        holdUntil = Stopwatch.GetTimestamp() + holdTicks; // the script may answer before the next tick
        phase = (int)Phase.None; // a free ride: the crossing's stick lock must not carry over
        dropNow = false;
        takingOff = false;
        holdRide = true;
        rideRequest = TreeHawk;
        Log.Info($"[HAWK] ride asked for the local player, no drop for {holdSeconds} s once it starts");
        return true;
    }

    /// <summary>Takes back a ride the script has not started yet. Nothing happens to a ride that has.</summary>
    public static void CancelRequest()
    {
        if (rideRequest == 0)
            return;
        rideRequest = 0;
        holdRide = false;
        Log.Info("[HAWK] ride request taken back");
    }

    /// <summary>
    /// Every tick: keeps the swap while the crossing is wanted (a Battle Royale match), ends the dive and the ride hold when
    /// their time is up, and logs what the hook did.
    /// </summary>
    public static void Update(LocalPlayer? localPlayer, bool crossingWanted)
    {
        if (localPlayer is not null)
            localCharacter = localPlayer.Address;

        if (crossingWanted != crossing)
        {
            crossingStarted = false;
            crossing = crossingWanted;
            phase = (int)Phase.None;
            Log.Info($"[HAWK] crossing {(crossingWanted ? "on: start rides cruise the crossing line" : "off")}");
        }
        if (crossingWanted)
            EnsureSwapped();

        LogCounts();
        UpdateCrossing();
        UpdateRideHold();
    }

    static void LogCounts()
    {
        if (crossingsStarted != crossingsLogged)
        {
            crossingsLogged = crossingsStarted;
            Log.Info("[HAWK] start ride turned into the crossing: cruising the line, start animation cut");
        }
        if (nativeTreeRides != nativeLogged)
        {
            nativeLogged = nativeTreeRides;
            Log.Info("[HAWK] the game started a tree ride itself (Spectral Hawk Tree): no cruise lock on it");
        }
        if (ridesStarted != ridesLogged)
        {
            ridesLogged = ridesStarted;
            Log.Info("[HAWK] the script started the asked ride");
        }
    }

    static void UpdateCrossing()
    {
        if (skipAnimation)
        {
            skipSince ??= Stopwatch.GetTimestamp();
            if (Stopwatch.GetElapsedTime(skipSince.Value).TotalMilliseconds >= SkipWindowMs)
            {
                skipAnimation = false;
                skipSince = null;
            }
        }

        if (phase == (int)Phase.Dive)
        {
            diveSince ??= Stopwatch.GetTimestamp();
            if (Stopwatch.GetElapsedTime(diveSince.Value).TotalMilliseconds >= DiveMs)
                phase = (int)Phase.DiveOver;
        }
        else
            diveSince = null;

        int now = phase;
        if (now != phaseLogged)
        {
            string extra = now == (int)Phase.Dive ? $" (stick {diveTrigger})" : "";
            Log.Info($"[HAWK] crossing phase {(Phase)phaseLogged} -> {(Phase)now}{extra}");
            phaseLogged = now;
        }
    }

    static void UpdateRideHold()
    {
        if (dropNow && Stopwatch.GetTimestamp() >= dropUntil)
        {
            dropNow = false;
            takingOff = false;
            Log.Info($"[HAWK] drop window over ({dropReason}): {(dropTaken ? "the script took it" : "the script never asked")}");
        }

        if (!holdRide)
            return;
        if (rideRequest != 0)
            holdUntil = Stopwatch.GetTimestamp() + holdTicks; // not started yet: the hold counts from the start
        else if (Stopwatch.GetTimestamp() >= holdUntil)
            DropNow("ride hold over");
    }

    /// <summary>
    /// Swaps the env switch for EnvHook. Refuses when the slot holds anything but the game's own function (another build,
    /// or another mod swapped it).
    /// </summary>
    static bool EnsureSwapped()
    {
        nint environment = GameMemory.Read<nint>(GameMemory.ExeBase + Offsets.Executable.ScriptEnvironment);
        if (environment == 0)
            return Refuse("no script environment yet");

        nint slot = environment + Offsets.ScriptEnvironment.Switch;
        nint hook = (nint)(delegate* unmanaged<uint, nint, nint, nint, ulong>)&EnvHook;
        nint gameSwitch = GameMemory.ExeBase + Offsets.GameFunctions.ScriptEnvironmentSwitch;
        nint current = GameMemory.Read<nint>(slot);
        if (current == hook)
            return true;
        if (current != gameSwitch)
            return Refuse($"the env switch holds 0x{current:X}, not the game's exe+0x{Offsets.GameFunctions.ScriptEnvironmentSwitch:X}");

        // Set before the swap: the first call into the hook needs them. One atomic store, so a game thread sees the old or
        // the new pointer, never a mix.
        originalSwitch = gameSwitch;
        luaToInteger = GameMemory.ExeBase + Offsets.GameFunctions.LuaToInteger;
        if (Interlocked.CompareExchange(ref *(nint*)slot, hook, gameSwitch) != gameSwitch)
            return Refuse("the env switch changed while swapping");

        lastRefusal = null;
        Log.Info($"[HAWK] env switch swapped: environment 0x{environment:X}, exe+0x{Offsets.GameFunctions.ScriptEnvironmentSwitch:X} -> mod");
        return true;
    }

    static bool Refuse(string why)
    {
        if (why != lastRefusal)
            Log.Info($"[HAWK] not swapped: {why}");
        lastRefusal = why;
        return false;
    }

    [UnmanagedCallersOnly]
    static ulong EnvHook(uint id, nint luaState, nint character, nint r9)
    {
        ulong answer = ((delegate* unmanaged<uint, nint, nint, nint, ulong>)originalSwitch)(id, luaState, character, r9);
        nint local = localCharacter;
        if (character == 0)
            return answer;
        if (character != local)
        {
            if (crossing && id is BirdEventId or BirdEscapeTimeId or IsAnimEndId)
                return MatchDirections.RideAnswer(character, id, answer);
            return answer;
        }

        // The script keeps only the low 32 bits of the answer.
        int value = (int)(uint)answer;
        Phase current = (Phase)phase;
        if (id == BirdEscapeTimeId)
            takingOff = false; // only the ride's loop asks it
        switch (id)
        {
            case IsAnimEndId when skipAnimation || (dropNow && takingOff):
                return LuaTrue;

            case GetSpEffectId when crossing && current == Phase.Dive && LuaInteger(luaState, 2) == HawkSpeedSpEffect:
                // First call of a pair = the speed check (TRUE), second = "exits off?" (the game's own answer: exits stay on).
                boostParity = !boostParity;
                return boostParity ? LuaTrue : answer;

            case BirdEventId:
                if (rideRequest != 0)
                {
                    int ride = rideRequest;
                    rideRequest = 0;
                    takingOff = true;
                    ridesStarted++;
                    return (uint)ride;
                }
                if (crossing && value == StartHawk)
                {
                    phase = (int)Phase.Cruise;
                    boostParity = false;
                    skipAnimation = true;
                    crossingsStarted++;
                    crossingStarted = true;
                    return TreeHawk;
                }
                // A ride the game starts as a tree ride (Spectral Hawk Tree) stays vanilla: no lock, no dive.
                if (value == TreeHawk && current != Phase.None)
                {
                    phase = (int)Phase.None;
                    nativeTreeRides++;
                }
                if (dropNow && letGo)
                {
                    dropTaken |= !takingOff;
                    return RouteEnd;
                }
                return answer;

            case BirdDirectionTimeId when crossing && current == Phase.Cruise:
                if (value < DiveHold)
                    return 0; // no stick: the hawk holds the route
                diveTrigger = value;
                phase = (int)Phase.Dive;
                return answer;

            case BirdEscapeTimeId when dropNow && !letGo:
                dropTaken = true;
                return EscapeFall;

            case BirdEscapeTimeId when value >= EscapeFall && (holdRide || dropNow || (crossing && current == Phase.Dive)):
                return EscapeFall - 1;

            default:
                return answer;
        }
    }

    /// <summary>
    /// Lua argument `index` of the current env call as an integer (0 when missing or not a number), through the game's own
    /// reader (it bounds-checks the index and never raises; MEMORY_MAP §14).
    /// </summary>
    static int LuaInteger(nint luaState, int index) =>
        luaToInteger == 0 || luaState == 0 ? 0 : ((delegate* unmanaged<nint, int, int>)luaToInteger)(luaState, index);
}
