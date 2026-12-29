using System.Runtime.InteropServices;
using Nightclash.GameApi.Game;

namespace Nightclash.GameApi.Repositories;

/// <summary>
/// The game's own choice list (the window of the Roundtable's dialogues) and what it takes to open one from code: the same
/// calls, in the same order, as the game's "use this item?" window (MEMORY_MAP §33). The game builds and owns every window.
/// </summary>
internal static unsafe class MenuRepository
{
    /// <summary>
    /// What TakeChosenRow answers when no row was chosen. Rows count from 1.
    /// </summary>
    public const int NoChoice = -1;

    /// <summary>
    /// One window the game opened, as GameFunctions.OpenChoiceWindow writes it (so the fields keep this order). The job is only
    /// compared, never followed: the game frees it on its own.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly record struct Window
    {
        /// <summary>
        /// The game's job behind the window.
        /// </summary>
        public nint Job { get; init; }

        /// <summary>
        /// The window's number: the game counts up with every window it opens.
        /// </summary>
        public long Id { get; init; }
    }

    /// <summary>
    /// One row of the choice list, as GameFunctions.AddChoice takes it (so the fields keep this order).
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct ChoiceRow
    {
        /// <summary>
        /// The row's text.
        /// </summary>
        public required int TextId { get; init; }

        /// <summary>
        /// What the game gives back when this row is chosen (row 1 is the first).
        /// </summary>
        public required int Number { get; init; }

        /// <summary>
        /// Where the row sits in the list.
        /// </summary>
        public required int SortOrder { get; init; }

        /// <summary>
        /// The game's "highlighted" byte for the row (MEMORY_MAP §33); our rows pass 0.
        /// </summary>
        public required int Highlighted { get; init; }
    }

    /// <summary>
    /// The list GameFunctions.CreateListJob makes a window of (so the fields keep this order).
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct ListRequest
    {
        /// <summary>
        /// The game's choice list, with the rows already in it.
        /// </summary>
        public required nint Choices { get; init; }

        /// <summary>
        /// The title's text.
        /// </summary>
        public required int TitleId { get; init; }

        /// <summary>
        /// Which text table the title is in.
        /// </summary>
        public required byte TitleTable { get; init; }

        /// <summary>
        /// Whether the game asks a question of its own first.
        /// </summary>
        public required byte Kind { get; init; }
    }

    private const byte TitleFromMenuTexts = 5; // which text table the title's id is looked up in: 5 = the menu texts (CL_MenuText)
    private const byte PlainList = 0; // 0x0C puts a confirmation question of the game's own in front of the list

    /// <summary>
    /// The game functions the choice list calls are the ones of game 1.03.3. False (and the log says which one) when not: then
    /// no list may be opened.
    /// </summary>
    public static bool HasKnownGameFunctions()
    {
        (int Function, byte[] FirstBytes)[] signatures =
        [
            (Offsets.GameFunctions.ClearChoices, [0x48, 0x89, 0x5C, 0x24, 0x10, 0x48, 0x89, 0x6C, 0x24, 0x18, 0x48, 0x89, 0x74, 0x24, 0x20, 0x57]),
            (Offsets.GameFunctions.AddChoice, [0x48, 0x89, 0x5C, 0x24, 0x10, 0x55, 0x56, 0x57, 0x48, 0x83, 0xEC, 0x20, 0x48, 0x8B, 0xEA, 0x48]),
            (Offsets.GameFunctions.OpenChoiceWindow, [0x4C, 0x8B, 0xDC, 0x53, 0x48, 0x81, 0xEC, 0x80, 0x00, 0x00, 0x00, 0x48, 0x8B, 0x05]),
            (Offsets.GameFunctions.CreateListJob, [0x48, 0x89, 0x5C, 0x24, 0x20, 0x55, 0x56, 0x57, 0x41, 0x54, 0x41, 0x55, 0x41, 0x56, 0x41, 0x57]),
            (Offsets.GameFunctions.CloseWindows, [0x48, 0x8B, 0x0D, 0xF1, 0xE0, 0x3A, 0x03, 0x48, 0x85, 0xC9, 0x74, 0x0A, 0xBA, 0xFF, 0xFF, 0xFF]),
        ];

        foreach ((int function, byte[] firstBytes) in signatures)
            for (int index = 0; index < firstBytes.Length; index++)
                if (GameMemory.Read<byte>(GameMemory.ExeBase + function + index) != firstBytes[index])
                {
                    Log.Error($"[MENU] exe+0x{function:X} does not match game 1.03.3: no menu opens");
                    return false;
                }
        return true;
    }

    /// <summary>
    /// Whether a window may open now: the player is in the world, and no window of the game is open or on its way.
    /// </summary>
    public static bool CanOpenWindow()
    {
        const uint BusyWindows = 0xFFFEFFC9; // the open-window bits that stop a dialogue's side menu from opening, as the game tests them

        nint controller = GetMenuController();
        return controller != 0
            && IsPlayerInWorld()
            && (GameMemory.Read<uint>(GetMenuManager() + Offsets.MenuManager.OpenWindows) & BusyWindows) == 0
            && GameMemory.Read<nint>(controller + Offsets.MenuController.WindowJob) == 0;
    }

    /// <summary>
    /// Which of the game's windows are open, for the log: 0 = none, 0x11 = the pause menu, 0x100 = the map (MEMORY_MAP §19).
    /// </summary>
    public static uint GetOpenWindows()
    {
        nint manager = GetMenuManager();
        return manager == 0 ? 0 : GameMemory.Read<uint>(manager + Offsets.MenuManager.OpenWindows);
    }

    /// <summary>
    /// GAME THREAD, only after CanOpenWindow. Opens the choice list with the title and one row per text id; row 1 is the first.
    /// The game copies the texts now, so they can change right after. Null when the game did not open it.
    /// </summary>
    public static Window? OpenChoiceList(int titleId, ReadOnlySpan<int> rowTextIds)
    {
        UpdateChoices(rowTextIds);
        var open = (delegate* unmanaged<Window*, int, byte, byte, nint>)(GameMemory.ExeBase + Offsets.GameFunctions.OpenChoiceWindow);
        Window window = default;
        open(&window, titleId, TitleFromMenuTexts, PlainList);
        return IsWindowOpen(window) ? window : null;
    }

    /// <summary>
    /// GAME THREAD. The same list as a job for another part of the game to run, which then owns it: `job` receives it and `components` is
    /// what that part gives the windows it makes. False when the game's menus are not there or it made none.
    /// </summary>
    public static bool CreateChoiceListJob(nint job, nint components, int titleId, ReadOnlySpan<int> rowTextIds)
    {
        nint controller = GetMenuController();
        if (controller == 0)
        {
            return false;
        }

        UpdateChoices(rowTextIds);
        ListRequest request = new()
        {
            Choices = controller + Offsets.MenuController.Choices,
            TitleId = titleId,
            TitleTable = TitleFromMenuTexts,
            Kind = PlainList,
        };
        *(nint*)job = 0;
        ((delegate* unmanaged<ListRequest*, nint, nint, void>)(GameMemory.ExeBase + Offsets.GameFunctions.CreateListJob))(&request, job, components);
        return *(nint*)job != 0;
    }

    /// <summary>
    /// GAME THREAD. Puts one row per text id in the game's choice list; row 1 is the first.
    /// </summary>
    private static void UpdateChoices(ReadOnlySpan<int> rowTextIds)
    {
        nint choices = GetMenuController() + Offsets.MenuController.Choices;
        var clear = (delegate* unmanaged<nint, nint>)(GameMemory.ExeBase + Offsets.GameFunctions.ClearChoices);
        var add = (delegate* unmanaged<nint, ChoiceRow*, nint>)(GameMemory.ExeBase + Offsets.GameFunctions.AddChoice);

        clear(choices);
        for (int index = 0; index < rowTextIds.Length; index++)
        {
            ChoiceRow row = new() { TextId = rowTextIds[index], Number = index + 1, SortOrder = index, Highlighted = 0 };
            add(choices, &row);
        }
    }

    /// <summary>
    /// Whether that window is still the game's current one.
    /// </summary>
    public static bool IsWindowOpen(Window window)
    {
        nint controller = GetMenuController();
        return controller != 0
            && window.Job != 0
            && GameMemory.Read<nint>(controller + Offsets.MenuController.WindowJob) == window.Job
            && (window.Id == 0 || GameMemory.Read<long>(controller + Offsets.MenuController.WindowId) == window.Id);
    }

    /// <summary>
    /// GAME THREAD. The row chosen in the list that just closed, or NoChoice. It also puts NoChoice back, as the game does after
    /// reading it: the next dialogue must not take our answer for its own.
    /// </summary>
    public static int TakeChosenRow()
    {
        nint controller = GetMenuController();
        if (controller == 0)
            return NoChoice;

        int choice = GameMemory.Read<int>(controller + Offsets.MenuController.Choice);
        GameMemory.Write(controller + Offsets.MenuController.Choice, NoChoice);
        return choice;
    }

    /// <summary>
    /// GAME THREAD. Closes every window the game has open, like a dialogue that ends while its menu is up.
    /// </summary>
    public static void CloseAllWindows() => ((delegate* unmanaged<void>)(GameMemory.ExeBase + Offsets.GameFunctions.CloseWindows))();

    /// <summary>
    /// False in the menus before the world and in loading screens: the game has no player of ours yet.
    /// </summary>
    private static bool IsPlayerInWorld()
    {
        nint worldCharacterManager = GameMemory.Read<nint>(GameMemory.ExeBase + Offsets.Executable.WorldChrManSlot);
        nint entries = worldCharacterManager == 0 ? 0 : GameMemory.Read<nint>(worldCharacterManager + Offsets.WorldCharacterManager.PlayerListEntries);
        return entries != 0 && GameMemory.Read<nint>(entries) != 0;
    }

    /// <summary>
    /// For the log: what CanOpenWindow reads (the player in the world, the open-window bits, the window job).
    /// </summary>
    public static string GetWindowState()
    {
        nint controller = GetMenuController();
        nint job = controller == 0 ? 0 : GameMemory.Read<nint>(controller + Offsets.MenuController.WindowJob);
        return $"in world {IsPlayerInWorld()}, open windows 0x{GetOpenWindows():X}, window job 0x{job:X}";
    }

    private static nint GetMenuManager() => GameMemory.Read<nint>(GameMemory.ExeBase + Offsets.Executable.MenuManager);

    private static nint GetMenuController()
    {
        nint manager = GetMenuManager();
        return manager == 0 ? 0 : GameMemory.Read<nint>(manager + Offsets.MenuManager.Controller);
    }
}
