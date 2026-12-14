using Nightclash.GameApi.Game;

namespace Nightclash.GameApi.Services;

/// <summary>
/// Tells when the game arrives at its main menu: at startup, and every time the player quits to it. A loading screen between the
/// Roundtable and an expedition is not an arrival (MEMORY_MAP §34).
/// How: the game runs the main menu's steps from a table of function pointers; the entry of the step that opens the main menu
/// points at our function, which counts and runs the game's. No game code is changed.
/// </summary>
public static unsafe class MainMenuService
{
    static bool hooked;
    static int arrivals;
    static delegate* unmanaged<nint, nint, void> openMainMenu;

    /// <summary>
    /// Startup. Throws when the table is not the one we know (quitting to the main menu is then not noticed).
    /// </summary>
    public static void Init()
    {
        if (hooked)
            return;

        nint entry = GameMemory.ExeBase + Offsets.Executable.OpenMainMenuStep;
        nint original = GameMemory.ExeBase + Offsets.GameFunctions.OpenMainMenu;
        if (GameMemory.Read<nint>(entry) != original)
            throw new InvalidOperationException("the main menu's step table does not match game 1.03.3");

        openMainMenu = (delegate* unmanaged<nint, nint, void>)original;
        GameMemory.Write(entry, (nint)(delegate* unmanaged<nint, nint, void>)&OnOpenMainMenu);
        hooked = true;
        Log.Info("[MAIN-MENU] the game's arrivals at the main menu are seen");
    }

    /// <summary>
    /// Whether the game arrived at the main menu since the last call. Ask before reading the session: our player is gone by then.
    /// </summary>
    public static bool TakeArrival() => Interlocked.Exchange(ref arrivals, 0) != 0;

    /// <summary>
    /// GAME THREAD.
    /// </summary>
    [System.Runtime.InteropServices.UnmanagedCallersOnly]
    static void OnOpenMainMenu(nint step, nint time)
    {
        Interlocked.Increment(ref arrivals);
        openMainMenu(step, time);
    }
}
