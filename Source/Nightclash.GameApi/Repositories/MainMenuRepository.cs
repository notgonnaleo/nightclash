using System.Runtime.InteropServices;
using Nightclash.GameApi.Game;

namespace Nightclash.GameApi.Repositories;

/// <summary>
/// Tells when the player quit to the game's main menu. A loading screen between the Roundtable and an expedition is not that
/// (MEMORY_MAP §34).
/// How: the game runs the main menu's steps from a table of function pointers. Three entries point at our functions, which note the
/// step and run the game's: the one that waits while a character is loaded, and the two that bring the main menu back after it.
/// No game code is changed.
/// </summary>
public static unsafe class MainMenuRepository
{
    /// <summary>
    /// Entries of the main menu's step table (used by every function below).
    /// </summary>
    private const int BeginLogo = 2, BeginTitle = 3, GameStepWait = 7;

    private static bool watching;
    private static int lastStep = -1; // game thread writes, mod thread reads
    private static int loggedStep = -1;
    private static int returns; // returns to the main menu not taken yet
    private static delegate* unmanaged<nint, nint, void> beginLogo, beginTitle, gameStepWait;

    /// <summary>
    /// Startup. Throws when the table is not the one we know (quitting to the main menu is then not noticed).
    /// </summary>
    public static void WatchMainMenuSteps()
    {
        if (watching)
            return;

        beginLogo = GetStepFunction(BeginLogo, "BeginLogo");
        beginTitle = GetStepFunction(BeginTitle, "BeginTitle");
        gameStepWait = GetStepFunction(GameStepWait, "GameStepWait");
        GameMemory.Write(GetStepEntry(BeginLogo), (nint)(delegate* unmanaged<nint, nint, void>)&OnBeginLogo);
        GameMemory.Write(GetStepEntry(BeginTitle), (nint)(delegate* unmanaged<nint, nint, void>)&OnBeginTitle);
        GameMemory.Write(GetStepEntry(GameStepWait), (nint)(delegate* unmanaged<nint, nint, void>)&OnGameStepWait);
        watching = true;
        Log.Info("[MAIN-MENU] the main menu's steps are seen");
    }

    /// <summary>
    /// Whether the player quit to the main menu since the last call. Ask before reading the snapshot: our player is gone by then.
    /// </summary>
    public static bool TakeReturnToMainMenu()
    {
        int step = Volatile.Read(ref lastStep);
        if (step != loggedStep)
        {
            loggedStep = step;
            Log.Info($"[MAIN-MENU] the game is at {(step == GameStepWait ? "a loaded character" : $"main menu step {step}")}");
        }
        return Interlocked.Exchange(ref returns, 0) != 0;
    }

    private static nint GetStepEntry(int step) => GameMemory.ExeBase + Offsets.Executable.TitleSteps + step * 2 * sizeof(nint);

    /// <summary>
    /// What the entry points at now, checked by the step's name beside it. Not by the function: another mod of the game can have put
    /// its own there already (entry 2 did not hold the game's function in the game on 2026-12-14), and ours then runs theirs.
    /// </summary>
    private static delegate* unmanaged<nint, nint, void> GetStepFunction(int step, string name)
    {
        nint text = GameMemory.Read<nint>(GetStepEntry(step) + sizeof(nint));
        string expected = $"TitleStep::STEP_{name}";
        char[] read = new char[expected.Length];
        for (int i = 0; i < read.Length; i++)
            read[i] = (char)GameMemory.Read<ushort>(text + i * 2);
        nint function = GameMemory.Read<nint>(GetStepEntry(step));
        if (new string(read) != expected || function == 0)
            throw new InvalidOperationException($"step {step} of the main menu's table is not {name} (game 1.03.3)");
        if (function != GameMemory.ExeBase + GetGameStepFunction(step))
            Log.Info($"[MAIN-MENU] step {name} already points outside the game's own function: ours runs that one");
        return (delegate* unmanaged<nint, nint, void>)function;
    }

    /// <summary>
    /// Where the game's own function of a step is.
    /// </summary>
    private static int GetGameStepFunction(int step) => step switch
    {
        BeginLogo => Offsets.GameFunctions.TitleBeginLogo,
        BeginTitle => Offsets.GameFunctions.TitleBeginTitle,
        _ => Offsets.GameFunctions.TitleGameStepWait,
    };

    /// <summary>
    /// GAME THREAD, as the three below. The game leaves the step of the loaded character only when that whole game has ended.
    /// </summary>
    private static void NoteStep(int step)
    {
        if (step != GameStepWait && lastStep == GameStepWait)
            Interlocked.Increment(ref returns);
        Volatile.Write(ref lastStep, step);
    }

    [UnmanagedCallersOnly]
    private static void OnBeginLogo(nint title, nint time)
    {
        NoteStep(BeginLogo);
        beginLogo(title, time);
    }

    [UnmanagedCallersOnly]
    private static void OnBeginTitle(nint title, nint time)
    {
        NoteStep(BeginTitle);
        beginTitle(title, time);
    }

    [UnmanagedCallersOnly]
    private static void OnGameStepWait(nint title, nint time)
    {
        NoteStep(GameStepWait);
        gameStepWait(title, time);
    }
}
