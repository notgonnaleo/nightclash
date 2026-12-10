using System.Runtime.InteropServices;
using Nightclash.Mod.Game;

namespace Nightclash.Mod.Services;

internal static unsafe class ArenaDepartureService
{
    // The call sites (Offsets.CallSites) are inside CSQuickMatchingCtrl's multiplayer HeroReSelectWait and StartCutscene
    // steps. Other timers and movies use different sites.

    static nint tick, play;
    static bool timerInstalled, movieInstalled;
    static volatile bool active;
    static int selections, movies;

    internal static string Status => $"selection={Volatile.Read(ref selections)},cutscene={Volatile.Read(ref movies)}";

    internal static bool Install(nint exeBase)
    {
        tick = exeBase + Offsets.GameFunctions.CountdownTick;
        play = exeBase + Offsets.GameFunctions.PlayMovie;
        try
        {
            if (!timerInstalled)
            {
                CallSitePatcher.Redirect(exeBase, exeBase + Offsets.CallSites.SelectionTick, tick,
                    (nint)(delegate* unmanaged<nint, nint, void>)&TickSelection);
                timerInstalled = true;
            }
            if (!movieInstalled)
            {
                CallSitePatcher.Redirect(exeBase, exeBase + Offsets.CallSites.DepartureMovie, play,
                    (nint)(delegate* unmanaged<nint, nint, byte>)&PlayDepartureMovie);
                movieInstalled = true;
            }
            return true;
        }
        catch (Exception error)
        {
            Log.Error($"[ARENA-DEPARTURE] {error.Message}");
            return false;
        }
    }

    internal static void Begin(bool skipScreens)
    {
        Interlocked.Exchange(ref selections, 0);
        Interlocked.Exchange(ref movies, 0);
        active = skipScreens;
    }

    internal static void End()
    {
        if (active)
        {
            active = false;
            Log.Info($"[ARENA-DEPARTURE] {Status}");
        }
    }

    [UnmanagedCallersOnly]
    static void TickSelection(nint timer, nint delta)
    {
        if (active)
        {
            // The next two native checks both read the remaining seconds at timer+8.
            // Expiry lets the game commit the selection and notify its peers.
            *(float*)(timer + 8) = 0;
            Interlocked.Increment(ref selections);
        }
        ((delegate* unmanaged<nint, nint, void>)tick)(timer, delta);
    }

    [UnmanagedCallersOnly]
    static byte PlayDepartureMovie(nint remo, nint request)
    {
        if (!active)
            return ((delegate* unmanaged<nint, nint, byte>)play)(remo, request);

        // WaitCutscene polls whether a movie is playing, then advances the native
        // controller itself. All the other StartCutscene work still runs.
        Interlocked.Increment(ref movies);
        return 0;
    }
}
