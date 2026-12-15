using System.Runtime.InteropServices;
using Nightclash.GameApi.Game;

namespace Nightclash.GameApi.Repositories;

/// <summary>
/// The game's own choice list (the window of the Roundtable's dialogues) and what it takes to open one from code: the same
/// calls, in the same order, as the game's "use this item?" window (MEMORY_MAP §33). The game builds and owns every object.
/// </summary>
internal static unsafe class MenuRepository
{
    /// <summary>
    /// What TakeChoice answers when no row was chosen. Rows count from 1.
    /// </summary>
    public const int NoChoice = -1;

    /// <summary>
    /// Which text table the title's id is looked up in: 5 = the menu texts (CL_MenuText).
    /// </summary>
    const byte TitleFromMenuTexts = 5;

    /// <summary>
    /// 0x0C adds a confirmation question of the game's own in front of the list; any other value does not.
    /// </summary>
    const byte PlainList = 0;

    /// <summary>
    /// The open-window bits that stop a dialogue's side menu from opening, as the game tests them.
    /// </summary>
    const uint BusyWindows = 0xFFFEFFC9;

    static readonly (int Function, byte[] FirstBytes)[] Signatures =
    [
        (Offsets.GameFunctions.ClearChoices, [0x48, 0x89, 0x5C, 0x24, 0x10, 0x48, 0x89, 0x6C, 0x24, 0x18, 0x48, 0x89, 0x74, 0x24, 0x20, 0x57]),
        (Offsets.GameFunctions.AddChoice, [0x48, 0x89, 0x5C, 0x24, 0x10, 0x55, 0x56, 0x57, 0x48, 0x83, 0xEC, 0x20, 0x48, 0x8B, 0xEA, 0x48]),
        (Offsets.GameFunctions.OpenChoiceWindow, [0x4C, 0x8B, 0xDC, 0x53, 0x48, 0x81, 0xEC, 0x80, 0x00, 0x00, 0x00, 0x48, 0x8B, 0x05]),
        (Offsets.GameFunctions.CloseWindows, [0x48, 0x8B, 0x0D, 0xF1, 0xE0, 0x3A, 0x03, 0x48, 0x85, 0xC9, 0x74, 0x0A, 0xBA, 0xFF, 0xFF, 0xFF]),
    ];

    /// <summary>
    /// One window the game opened. The job is only compared, never followed: the game frees it on its own.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly record struct Window(nint Job, long Id);

    [StructLayout(LayoutKind.Sequential)]
    readonly record struct Choice(int TextId, int Number, int SortOrder, int Highlighted);

    /// <summary>
    /// Throws when the functions are not the ones of game 1.03.3.
    /// </summary>
    public static void EnsureGameFunctions() => Ensure(Signatures);

    internal static void Ensure((int Function, byte[] FirstBytes)[] signatures)
    {
        foreach ((int function, byte[] firstBytes) in signatures)
            for (int index = 0; index < firstBytes.Length; index++)
                if (GameMemory.Read<byte>(GameMemory.ExeBase + function + index) != firstBytes[index])
                    throw new InvalidOperationException($"exe+0x{function:X} does not match game 1.03.3");
    }

    /// <summary>
    /// Whether a window may open now: the player is in the world, and no window of the game is open or on its way.
    /// </summary>
    public static bool CanOpen()
    {
        nint controller = Controller();
        return controller != 0
            && PlayerRepository.IsLocalPlayerLoaded()
            && (GameMemory.Read<uint>(Manager() + Offsets.MenuManager.OpenWindows) & BusyWindows) == 0
            && GameMemory.Read<nint>(controller + Offsets.MenuController.WindowJob) == 0;
    }

    /// <summary>
    /// The game's open-window bits, for the log: 0 = none, 0x11 = the pause menu, 0x100 = the map (MEMORY_MAP §19).
    /// </summary>
    public static uint OpenWindows()
    {
        nint manager = Manager();
        return manager == 0 ? 0 : GameMemory.Read<uint>(manager + Offsets.MenuManager.OpenWindows);
    }

    /// <summary>
    /// GAME THREAD, only after CanOpen. Opens the list with the title and one row per text id; row 1 is the first.
    /// The game copies the texts now, so they can change right after. Null when the game did not open it.
    /// </summary>
    public static Window? Open(int titleId, ReadOnlySpan<int> rowTextIds)
    {
        nint choices = Controller() + Offsets.MenuController.Choices;
        var clear = (delegate* unmanaged<nint, nint>)(GameMemory.ExeBase + Offsets.GameFunctions.ClearChoices);
        var add = (delegate* unmanaged<nint, Choice*, nint>)(GameMemory.ExeBase + Offsets.GameFunctions.AddChoice);
        var open = (delegate* unmanaged<Window*, int, byte, byte, nint>)(GameMemory.ExeBase + Offsets.GameFunctions.OpenChoiceWindow);

        clear(choices);
        for (int index = 0; index < rowTextIds.Length; index++)
        {
            Choice choice = new(rowTextIds[index], index + 1, index, 0);
            add(choices, &choice);
        }

        Window window = default;
        open(&window, titleId, TitleFromMenuTexts, PlainList);
        return IsOpen(window) ? window : null;
    }

    /// <summary>
    /// Whether that window is still the game's current one.
    /// </summary>
    public static bool IsOpen(Window window)
    {
        nint controller = Controller();
        return controller != 0
            && window.Job != 0
            && GameMemory.Read<nint>(controller + Offsets.MenuController.WindowJob) == window.Job
            && (window.Id == 0 || GameMemory.Read<long>(controller + Offsets.MenuController.WindowId) == window.Id);
    }

    /// <summary>
    /// GAME THREAD. The row chosen in the list that just closed, or NoChoice. It also puts NoChoice back, as the game does after
    /// reading it: the next dialogue must not take our answer for its own.
    /// </summary>
    public static int TakeChoice()
    {
        nint controller = Controller();
        if (controller == 0)
            return NoChoice;
        int choice = GameMemory.Read<int>(controller + Offsets.MenuController.Choice);
        GameMemory.Write(controller + Offsets.MenuController.Choice, NoChoice);
        return choice;
    }

    /// <summary>
    /// GAME THREAD. Closes every window the game has open, like a dialogue that ends while its menu is up.
    /// </summary>
    public static void CloseWindows() => ((delegate* unmanaged<void>)(GameMemory.ExeBase + Offsets.GameFunctions.CloseWindows))();

    static nint Manager() => GameMemory.Read<nint>(GameMemory.ExeBase + Offsets.Executable.MenuManager);

    static nint Controller()
    {
        nint manager = Manager();
        return manager == 0 ? 0 : GameMemory.Read<nint>(manager + Offsets.MenuManager.Controller);
    }
}
