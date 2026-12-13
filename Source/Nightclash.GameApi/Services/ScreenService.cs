using System.Runtime.InteropServices;
using Nightclash.GameApi.Game;
using Nightclash.GameApi.Repositories;
using Nightclash.GameApi.UI;

namespace Nightclash.GameApi.Services;

/// <summary>
/// What happens inside the window of a menu: its layout file, the rows and parts that change while it is open, the buttons that
/// leave it open and the typing box. Three calls of the game are pointed at us: the one that opens a list window with a layout
/// file, the one each list window makes when it updates (writing only there means the window cannot be gone), and the one it
/// makes when the player presses a row.
/// </summary>
public static unsafe class ScreenService
{
    /// <summary>
    /// The game's own list, for a plain Menu. Left alone the game takes another file for a list of one or two rows, which is not
    /// loaded in the Roundtable: the window closes at once (re/GFX_UI.md §11).
    /// </summary>
    const string ListLayout = "03_000_ShopTop";

    /// <summary>
    /// The typing box gives up after this long without its layout file.
    /// </summary>
    const long TypingBoxGiveUpMs = 3_000;

    static readonly Dictionary<string, nint> FileNames = []; // the game keeps the pointer, so a name is never freed
    static nint nextFileName; // game thread: set just before MenuRepository.Open, taken by OnOpenLayout inside it

    internal static bool Ready { get; private set; }

    /// <summary>
    /// Startup, after MenuService.Init. Throws when the game does not match: then no Screen opens, menus still do.
    /// </summary>
    public static void Init()
    {
        if (Ready)
            return;
        WindowPartRepository.EnsureGameFunctions();
        LayoutRepository.EnsureGameFunctions();
        ListWindowRepository.EnsureGameFunctions();
        TextInputRepository.EnsureGameFunctions();
        CallSitePatcher.Redirect(GameMemory.ExeBase + Offsets.CallSites.OpenListLayout, GameMemory.ExeBase + Offsets.GameFunctions.OpenLayout,
            (nint)(delegate* unmanaged<nint, nint, nint, nint, nint>)&OnOpenLayout);
        CallSitePatcher.Redirect(GameMemory.ExeBase + Offsets.CallSites.ListWindowUpdate, GameMemory.ExeBase + Offsets.GameFunctions.UpdateListWindow,
            (nint)(delegate* unmanaged<nint, float, nint, nint>)&OnWindowUpdate);
        CallSitePatcher.Redirect(GameMemory.ExeBase + Offsets.CallSites.ChooseListRow, GameMemory.ExeBase + Offsets.GameFunctions.ChooseListRow,
            (nint)(delegate* unmanaged<nint, nint, byte, void>)&OnChooseRow);
        Ready = true;
        Log.Info("[SCREEN] ready");
    }

    /// <summary>
    /// GAME THREAD. Whether the screen's layout file is in memory. The first call starts loading it; ask again the next frame.
    /// </summary>
    internal static bool IsLayoutLoaded(Screen screen) => IsLayoutLoaded(screen.Layout.FileName);

    static bool IsLayoutLoaded(string layout)
    {
        nint fileName = FileName(layout);
        if (LayoutRepository.IsLoaded(fileName))
            return true;
        LayoutRepository.Load(fileName);
        return false;
    }

    static nint FileName(string name)
    {
        if (!FileNames.TryGetValue(name, out nint fileName))
            FileNames[name] = fileName = Marshal.StringToHGlobalUni(name);
        return fileName;
    }

    /// <summary>
    /// GAME THREAD, for a Screen once IsLayoutLoaded. MenuRepository.Open, with the menu's layout instead of the game's choice.
    /// </summary>
    internal static MenuRepository.Window? Open(Menu menu, int titleId, ReadOnlySpan<int> rowTextIds)
    {
        string layout = ListLayout;
        if (menu is Screen screen)
        {
            layout = screen.Layout.FileName;
            screen.Appeared = false;
            screen.Question = null;
            foreach (Part part in screen.Parts)
                part.Forget();
        }
        nextFileName = FileName(layout);
        try
        {
            MenuRepository.Window? window = MenuRepository.Open(titleId, rowTextIds);
            if (nextFileName != 0)
                Log.Error($"[SCREEN] \"{menu.Title}\": the game opened its own layout, not {layout}");
            return window;
        }
        finally
        {
            nextFileName = 0;
        }
    }

    [UnmanagedCallersOnly]
    static nint OnOpenLayout(nint job, nint context, nint layout, nint createWindow)
    {
        if (nextFileName != 0)
        {
            *(nint*)(layout + Offsets.LayoutRequest.FileName) = nextFileName; // the caller's own copy, on its stack
            nextFileName = 0;
        }
        return ((delegate* unmanaged<nint, nint, nint, nint, nint>)(GameMemory.ExeBase + Offsets.GameFunctions.OpenLayout))(job, context, layout, createWindow);
    }

    [UnmanagedCallersOnly]
    static nint OnWindowUpdate(nint window, float seconds, nint argument)
    {
        try
        {
            MenuService.WithShownMenu(window, &UpdateScreen);
        }
        catch (Exception error)
        {
            Log.Error($"[SCREEN] {error.Message}");
        }
        return ((delegate* unmanaged<nint, float, nint, nint>)(GameMemory.ExeBase + Offsets.GameFunctions.UpdateListWindow))(window, seconds, argument);
    }

    [UnmanagedCallersOnly]
    static void OnChooseRow(nint window, nint row, byte close)
    {
        try
        {
            if (MenuService.PressStayingButton(window, ListWindowRepository.CurrentRow(window)))
                return;
        }
        catch (Exception error)
        {
            Log.Error($"[SCREEN] {error.Message}");
        }
        ((delegate* unmanaged<nint, nint, byte, void>)(GameMemory.ExeBase + Offsets.GameFunctions.ChooseListRow))(window, row, close);
    }

    static void UpdateScreen(Screen screen, nint window)
    {
        WriteChanges(screen, window);
        if (screen.Question is { } question)
            Ask(screen, question, window);
    }

    /// <summary>
    /// Opens the typing box of a question, then waits for it to go away.
    /// </summary>
    static void Ask(Screen screen, Screen.TextQuestion question, nint window)
    {
        if (!question.Shown)
        {
            if (IsLayoutLoaded(TextInputRepository.Layout) && TextInputRepository.IsIdle(window))
            {
                question.Shown = true;
                TextInputRepository.Open(window, question.Text, question.X, question.Y);
                Log.Info($"[SCREEN] \"{screen.Title}\": typing box open, {Environment.TickCount64 - question.AskedMs} ms after it was asked for");
            }
            else if (Environment.TickCount64 - question.AskedMs > TypingBoxGiveUpMs)
            {
                screen.Question = null;
                Log.Error($"[SCREEN] \"{screen.Title}\": no typing box, {TextInputRepository.Layout}.gfx did not load or the window stayed busy");
            }
            return;
        }
        if (!TextInputRepository.IsIdle(window))
            return;

        screen.Question = null;
        string? text = TextInputRepository.TakeText();
        Log.Info($"[SCREEN] \"{screen.Title}\": typing box closed, {(text is null ? "nothing typed" : $"{text.Length} characters")}");
        if (text is not null)
            MenuService.Answer(() => question.Typed(text));
    }

    static void WriteChanges(Screen screen, nint window)
    {
        if (!screen.Appeared)
        {
            screen.Appeared = true;
            Log.Info($"[SCREEN] \"{screen.Title}\" is on the screen with layout {screen.Layout.FileName}");
        }
        foreach (Part part in screen.Parts)
        {
            if (part is Picture picture && picture.TakeIcon(out int icon))
                WindowPartRepository.SetIcon(window, part.Name, icon); // first: it also makes the picture visible
            if (part.TakeVisible(out bool visible))
                WindowPartRepository.SetVisible(window, part.Name, visible);
            if (part is Label label && label.TakeText(out string text))
                WindowPartRepository.SetText(window, part.Name, MenuService.CleanText(text, severalLines: true));
        }
    }
}
