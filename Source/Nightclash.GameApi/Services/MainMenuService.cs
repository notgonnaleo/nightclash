using System.Runtime.InteropServices;
using Nightclash.GameApi.Game;

namespace Nightclash.GameApi.Services;

/// <summary>
/// Tells when the player quit to the game's main menu. A loading screen between the Roundtable and an expedition is not that
/// (MEMORY_MAP §34).
/// How: the game runs the main menu's steps from a table of function pointers. Three entries point at our functions, which note the
/// step and run the game's: the one that waits while a character is loaded, and the two that bring the main menu back after it.
/// No game code is changed.
/// </summary>
public static unsafe class MainMenuService
{
    const int BeginLogo = 2, BeginTitle = 3, GameStepWait = 7; // entries of the table

    static bool hooked;
    static int lastStep = -1;
    static int loggedStep = -1;
    static int arrivals;
    static delegate* unmanaged<nint, nint, void> beginLogo, beginTitle, gameStepWait;

    /// <summary>
    /// Startup. Throws when the table is not the one we know (quitting to the main menu is then not noticed).
    /// </summary>
    public static void Init()
    {
        if (hooked)
            return;

        beginLogo = Known(BeginLogo, Offsets.GameFunctions.TitleBeginLogo);
        beginTitle = Known(BeginTitle, Offsets.GameFunctions.TitleBeginTitle);
        gameStepWait = Known(GameStepWait, Offsets.GameFunctions.TitleGameStepWait);
        GameMemory.Write(Entry(BeginLogo), (nint)(delegate* unmanaged<nint, nint, void>)&OnBeginLogo);
        GameMemory.Write(Entry(BeginTitle), (nint)(delegate* unmanaged<nint, nint, void>)&OnBeginTitle);
        GameMemory.Write(Entry(GameStepWait), (nint)(delegate* unmanaged<nint, nint, void>)&OnGameStepWait);
        hooked = true;
        Log.Info("[MAIN-MENU] the main menu's steps are seen");
    }

    /// <summary>
    /// Whether the player quit to the main menu since the last call. Ask before reading the session: our player is gone by then.
    /// </summary>
    public static bool TakeArrival()
    {
        int step = Volatile.Read(ref lastStep);
        if (step != loggedStep)
        {
            loggedStep = step;
            Log.Info($"[MAIN-MENU] the game is at {(step == GameStepWait ? "a loaded character" : $"main menu step {step}")}");
        }
        return Interlocked.Exchange(ref arrivals, 0) != 0;
    }

    static nint Entry(int step) => GameMemory.ExeBase + Offsets.Executable.TitleSteps + step * 2 * sizeof(nint);

    static delegate* unmanaged<nint, nint, void> Known(int step, int function)
    {
        nint original = GameMemory.ExeBase + function;
        if (GameMemory.Read<nint>(Entry(step)) != original)
            throw new InvalidOperationException($"step {step} of the main menu's table does not match game 1.03.3");
        return (delegate* unmanaged<nint, nint, void>)original;
    }

    /// <summary>
    /// GAME THREAD, as the three below. The game leaves the step of the loaded character only when that whole game has ended.
    /// </summary>
    static void Note(int step)
    {
        if (step != GameStepWait && lastStep == GameStepWait)
            Interlocked.Increment(ref arrivals);
        Volatile.Write(ref lastStep, step);
    }

    [UnmanagedCallersOnly]
    static void OnBeginLogo(nint title, nint time)
    {
        Note(BeginLogo);
        beginLogo(title, time);
    }

    [UnmanagedCallersOnly]
    static void OnBeginTitle(nint title, nint time)
    {
        Note(BeginTitle);
        beginTitle(title, time);
    }

    [UnmanagedCallersOnly]
    static void OnGameStepWait(nint title, nint time)
    {
        Note(GameStepWait);
        gameStepWait(title, time);
    }
}
