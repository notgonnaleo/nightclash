using System.Runtime.InteropServices;
using Nightclash.GameApi.Game;
using Nightclash.GameApi.Repositories;

namespace Nightclash.GameApi.UI;

/// <summary>
/// What happens inside the window of a menu: its layout file, the rows and parts that change while it is open, the buttons that
/// leave it open and the typing box. Three calls of the game are pointed at us: the one that opens a list window with a layout
/// file, the one each list window makes when it updates (writing only there means the window cannot be gone), and the one it
/// makes when the player presses a row.
/// </summary>
public static unsafe class ScreenHost
{
    private static readonly Dictionary<string, nint> FileNames = []; // the game keeps the pointer, so a name is never freed
    private static nint nextFileName; // game thread: set just before MenuRepository.OpenChoiceList, taken by OnOpenLayout inside it

    internal static bool Ready { get; private set; }

    /// <summary>
    /// Startup, after MenuHost.InstallMenus. Throws when the game does not match: then no Screen opens, menus still do.
    /// </summary>
    public static void InstallScreens()
    {
        if (Ready)
            return;
        if (!WindowPartRepository.HasKnownGameFunctions())
            throw new InvalidOperationException("the window part functions do not match game 1.03.3");
        if (!LayoutRepository.HasKnownGameFunctions())
            throw new InvalidOperationException("the layout functions do not match game 1.03.3");
        if (!ListWindowRepository.HasKnownGameFunctions())
            throw new InvalidOperationException("the list window functions do not match game 1.03.3");
        if (!TextInputRepository.HasKnownGameFunctions())
            throw new InvalidOperationException("the typing box functions do not match game 1.03.3");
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

    private static bool IsLayoutLoaded(string layout)
    {
        nint fileName = FileName(layout);
        if (LayoutRepository.IsLayoutLoaded(fileName))
            return true;
        LayoutRepository.StartLoadingLayout(fileName);
        return false;
    }

    private static nint FileName(string name)
    {
        if (!FileNames.TryGetValue(name, out nint fileName))
            FileNames[name] = fileName = Marshal.StringToHGlobalUni(name);
        return fileName;
    }

    /// <summary>
    /// GAME THREAD, for a Screen once IsLayoutLoaded. MenuRepository.OpenChoiceList, with the menu's layout instead of the game's choice.
    /// </summary>
    internal static MenuRepository.Window? Open(Menu menu, int titleId, ReadOnlySpan<int> rowTextIds)
    {
        // The game's own list, for a plain Menu. Left alone the game takes another file for a list of one or two rows, which is
        // not loaded in the Roundtable: the window closes at once (re/GFX_UI.md §11).
        const string ListLayout = "03_000_ShopTop";

        string layout = ListLayout;
        if (menu is Screen screen)
        {
            layout = screen.Layout.FileName;
            Forget(screen);
        }
        nextFileName = FileName(layout);
        try
        {
            MenuRepository.Window? window = MenuRepository.OpenChoiceList(titleId, rowTextIds);
            if (nextFileName != 0)
                Log.Error($"[SCREEN] \"{menu.Title}\": the game opened its own layout, not {layout}");
            return window;
        }
        finally
        {
            nextFileName = 0;
        }
    }

    /// <summary>
    /// GAME THREAD, for a Screen once IsLayoutLoaded. MenuRepository.CreateChoiceListJob with the screen's layout. False when the game made
    /// no window, or one with a layout of its own.
    /// </summary>
    internal static bool CreateJob(Screen screen, nint job, nint components, int titleId, ReadOnlySpan<int> rowTextIds)
    {
        Forget(screen);
        nextFileName = FileName(screen.Layout.FileName);
        try
        {
            return MenuRepository.CreateChoiceListJob(job, components, titleId, rowTextIds) && nextFileName == 0;
        }
        finally
        {
            nextFileName = 0;
        }
    }

    /// <summary>
    /// The screen's next window is a new one: nothing is written in it yet.
    /// </summary>
    private static void Forget(Screen screen)
    {
        screen.Appeared = false;
        screen.Question = null;
        foreach (Part part in screen.Parts)
        {
            part.Forget();
        }
    }

    [UnmanagedCallersOnly]
    private static nint OnOpenLayout(nint job, nint context, nint layout, nint createWindow)
    {
        if (nextFileName != 0)
        {
            *(nint*)(layout + Offsets.LayoutRequest.FileName) = nextFileName; // the caller's own copy, on its stack
            nextFileName = 0;
        }
        return ((delegate* unmanaged<nint, nint, nint, nint, nint>)(GameMemory.ExeBase + Offsets.GameFunctions.OpenLayout))(job, context, layout, createWindow);
    }

    [UnmanagedCallersOnly]
    private static nint OnWindowUpdate(nint window, float seconds, nint argument)
    {
        try
        {
            if (!ResultScreenHost.UpdateWindow(window))
            {
                MenuHost.WithShownMenu(window, &UpdateScreen);
            }
        }
        catch (Exception error)
        {
            Log.Error($"[SCREEN] {error.Message}");
        }
        return ((delegate* unmanaged<nint, float, nint, nint>)(GameMemory.ExeBase + Offsets.GameFunctions.UpdateListWindow))(window, seconds, argument);
    }

    [UnmanagedCallersOnly]
    private static void OnChooseRow(nint window, nint row, byte close)
    {
        try
        {
            ResultScreenHost.OnRowChosen(window);
            if (MenuHost.PressStayingButton(window, ListWindowRepository.GetCurrentRow(window)))
                return;
        }
        catch (Exception error)
        {
            Log.Error($"[SCREEN] {error.Message}");
        }
        ((delegate* unmanaged<nint, nint, byte, void>)(GameMemory.ExeBase + Offsets.GameFunctions.ChooseListRow))(window, row, close);
    }

    internal static void UpdateScreen(Screen screen, nint window)
    {
        WriteChanges(screen, window);
        if (screen.Question is { } question)
            Ask(screen, question, window);
    }

    /// <summary>
    /// Opens the typing box of a question, then waits for it to go away.
    /// </summary>
    private static void Ask(Screen screen, Screen.TextQuestion question, nint window)
    {
        const long TypingBoxGiveUpMs = 3_000; // the typing box gives up after this long without its layout file

        if (!question.Shown)
        {
            if (IsLayoutLoaded(TextInputRepository.TypingBoxLayout) && TextInputRepository.IsWindowIdle(window))
            {
                question.Shown = true;
                if (!TextInputRepository.OpenTypingBox(window, question.Text, question.X, question.Y))
                    return; // the log says why; the next frame finds the window idle and closes the question
                Log.Info($"[SCREEN] \"{screen.Title}\": typing box open, {Environment.TickCount64 - question.AskedMs} ms after it was asked for");
            }
            else if (Environment.TickCount64 - question.AskedMs > TypingBoxGiveUpMs)
            {
                screen.Question = null;
                Log.Error($"[SCREEN] \"{screen.Title}\": no typing box, {TextInputRepository.TypingBoxLayout}.gfx did not load or the window stayed busy");
            }
            return;
        }
        if (!TextInputRepository.IsWindowIdle(window))
            return;

        screen.Question = null;
        string? text = TextInputRepository.TakeTypedText();
        Log.Info($"[SCREEN] \"{screen.Title}\": typing box closed, {(text is null ? "nothing typed" : $"{text.Length} characters")}");
        if (text is not null)
            MenuHost.Answer(() => question.Typed(text));
    }

    private static void WriteChanges(Screen screen, nint window)
    {
        if (!screen.Appeared)
        {
            screen.Appeared = true;
            Log.Info($"[SCREEN] \"{screen.Title}\" is on the screen with layout {screen.Layout.FileName}");
        }
        foreach (Part part in screen.Parts)
        {
            if (part is Picture picture && picture.TakeIcon(out int icon))
                WindowPartRepository.UpdatePartIcon(window, part.Name, icon); // first: it also makes the picture visible
            if (part.TakeVisible(out bool visible))
                WindowPartRepository.UpdatePartVisible(window, part.Name, visible);
            PartPosition? position = part.TakePosition();
            if (position != null)
            {
                WindowPartRepository.UpdatePartPosition(window, part.Name, position.X, position.Y);
            }
            if (part is Animation animation && animation.TakeFrame(out int frame))
            {
                WindowPartRepository.UpdatePartFrame(window, part.Name, frame);
            }
            if (part is Label label && label.TakeText(out string text))
                WindowPartRepository.UpdatePartText(window, part.Name, MenuHost.CleanText(text, severalLines: true));
        }
    }
}
