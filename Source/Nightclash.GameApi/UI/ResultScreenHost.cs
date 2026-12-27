using System.Runtime.InteropServices;
using Nightclash.GameApi.Game;
using Nightclash.GameApi.Repositories;
using Nightclash.Shared;

namespace Nightclash.GameApi.UI;

/// <summary>
/// Puts a Screen of the mod in the place of the game's Result screen, the map with everyone's route after an expedition
/// (re/GFX_UI.md §11). The game asks for its Result screen in one place: there it gets our window instead, runs it like its own, and goes
/// on to the rewards when the player closes it. Without a screen of ours, or when ours cannot open, the game's own Result screen comes.
/// </summary>
public static unsafe class ResultScreenHost
{
    private static volatile Screen? next; // set by the mod thread: the screen the next Result becomes, null = the game's own
    private static volatile bool wasShown;
    private static bool installed;

    // Game thread only.
    private static Screen? loaded; // its layout file is in memory
    private static Screen? shown; // the game took it as its Result
    private static nint shownWindow; // 0 until its first update
    private static bool isRowChosen; // the game still has to write down the row the player chose

    /// <summary>
    /// The player saw the screen of the last UpdateResultScreen.
    /// </summary>
    public static bool WasShown => wasShown;

    /// <summary>
    /// A screen of ours waits for the next Result.
    /// </summary>
    internal static bool IsWaiting => next != null;

    /// <summary>
    /// Startup, after ScreenHost.InstallScreens. Throws when the game does not match: then the game's own Result screen stays.
    /// </summary>
    public static void InstallResultScreen()
    {
        if (installed)
        {
            return;
        }
        if (!ScreenHost.Ready)
        {
            throw new InvalidOperationException("the mod's own screens are off");
        }

        CallSitePatcher.Redirect(GameMemory.ExeBase + Offsets.CallSites.CreateResult, GameMemory.ExeBase + Offsets.GameFunctions.CreateResultJob,
            (nint)(delegate* unmanaged<nint, nint, nint>)&OnCreateResult);
        installed = true;
        Log.Info("[RESULT] ready");
    }

    /// <summary>
    /// Mod thread. The screen the player sees instead of the next Result, null for the game's own. Its texts can still change while it is
    /// open. Its rows only close it.
    /// </summary>
    public static void UpdateResultScreen(Screen? screen)
    {
        if (!installed)
        {
            return;
        }
        wasShown = false;
        next = screen;
    }

    /// <summary>
    /// GAME THREAD, once a frame: loads the layout file ahead of the Result, and forgets the window once the mod is done with it.
    /// </summary>
    internal static void OnFrame()
    {
        Screen? screen = next;
        if (screen == null && shown == null)
        {
            return;
        }

        try
        {
            // The next dialogue must not take our row for its own answer.
            if (isRowChosen && MenuRepository.TakeChosenRow() != MenuRepository.NoChoice)
            {
                isRowChosen = false;
            }
            if (screen == null)
            {
                shown = null;
                shownWindow = 0;
                isRowChosen = false;
            }
            else if (loaded != screen && ScreenHost.IsLayoutLoaded(screen))
            {
                loaded = screen;
            }
        }
        catch (Exception error)
        {
            next = null;
            shown = null;
            shownWindow = 0;
            isRowChosen = false;
            Log.Error($"[RESULT] the game's own Result screen stays: {error.Message}");
        }
    }

    /// <summary>
    /// GAME THREAD, from a list window's own update. True when it is the window in the Result's place: its texts are written here.
    /// </summary>
    internal static bool UpdateWindow(nint window)
    {
        if (shown == null)
        {
            return false;
        }
        if (shownWindow == 0)
        {
            shownWindow = window; // ours: the game opens no other list between the match and the Roundtable
        }
        if (window != shownWindow)
        {
            return false;
        }

        ScreenHost.UpdateScreen(shown, window);
        wasShown = true;
        return true;
    }

    /// <summary>
    /// GAME THREAD, when the player presses a row of a list window.
    /// </summary>
    internal static void OnRowChosen(nint window)
    {
        if (shown != null && window == shownWindow)
        {
            isRowChosen = true;
            Log.Info($"[RESULT] \"{shown.Title}\": closed by the player");
        }
    }

    /// <summary>
    /// GAME THREAD. The game builds what comes after an expedition and asks for its Result screen. Never throws into the game's code.
    /// </summary>
    [UnmanagedCallersOnly]
    private static nint OnCreateResult(nint job, nint components)
    {
        Screen? screen = next;
        if (screen != null)
        {
            try
            {
                string? problem = CreateResult(screen, job, components);
                if (problem == null)
                {
                    Log.Info($"[RESULT] \"{screen.Title}\" takes the place of the game's Result screen");
                    return job;
                }
                Log.Error($"[RESULT] the game's own Result screen opens: {problem}");
            }
            catch (Exception error)
            {
                Log.Error($"[RESULT] the game's own Result screen opens: {error.Message}");
            }
        }
        return ((delegate* unmanaged<nint, nint, nint>)(GameMemory.ExeBase + Offsets.GameFunctions.CreateResultJob))(job, components);
    }

    /// <summary>
    /// Makes our window in the Result's place. Null when it worked, else why not.
    /// </summary>
    private static string? CreateResult(Screen screen, nint job, nint components)
    {
        if (!ScreenHost.IsLayoutLoaded(screen))
        {
            return $"menu/{screen.Layout.FileName}.gfx is not loaded";
        }

        string[] rowTexts = [.. screen.GetRows().Select(button => button.Text)];
        Span<int> rowIds = stackalloc int[Menu.MaxRows];
        rowIds = rowIds[..rowTexts.Length];
        if (!MenuHost.WriteTexts(screen.Title, rowTexts, rowIds))
        {
            return "the game data's menu texts were not found";
        }
        if (!ScreenHost.CreateJob(screen, job, components, MenuTextIds.Title, rowIds))
        {
            return "the game did not make our window";
        }

        shown = screen;
        shownWindow = 0;
        isRowChosen = false;
        return null;
    }
}
