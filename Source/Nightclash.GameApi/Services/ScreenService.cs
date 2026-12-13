using System.Runtime.InteropServices;
using Nightclash.GameApi.Game;
using Nightclash.GameApi.Repositories;
using Nightclash.GameApi.UI;

namespace Nightclash.GameApi.Services;

/// <summary>
/// The layout file of each window MenuService opens, and the parts of a Screen, with two calls of the game pointed at us: the
/// one that opens a list window with a layout file, to choose the file, and the one each list window makes when it updates, to
/// write the parts that changed. Writing only there means the window cannot be gone.
/// </summary>
public static unsafe class ScreenService
{
    /// <summary>
    /// The game's own list, for a plain Menu. Left alone the game takes another file for a list of one or two rows, which is not
    /// loaded in the Roundtable: the window closes at once (re/GFX_UI.md §11).
    /// </summary>
    const string ListLayout = "03_000_ShopTop";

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
        CallSitePatcher.Redirect(GameMemory.ExeBase + Offsets.CallSites.OpenListLayout, GameMemory.ExeBase + Offsets.GameFunctions.OpenLayout,
            (nint)(delegate* unmanaged<nint, nint, nint, nint, nint>)&OnOpenLayout);
        CallSitePatcher.Redirect(GameMemory.ExeBase + Offsets.CallSites.ListWindowUpdate, GameMemory.ExeBase + Offsets.GameFunctions.UpdateListWindow,
            (nint)(delegate* unmanaged<nint, float, nint, nint>)&OnWindowUpdate);
        Ready = true;
        Log.Info("[SCREEN] ready");
    }

    /// <summary>
    /// GAME THREAD. Whether the screen's layout file is in memory. The first call starts loading it; ask again the next frame.
    /// </summary>
    internal static bool IsLayoutLoaded(Screen screen)
    {
        nint fileName = FileName(screen.Layout.FileName);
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
            MenuService.WithShownScreen(window, &WriteChanges);
        }
        catch (Exception error)
        {
            Log.Error($"[SCREEN] {error.Message}");
        }
        return ((delegate* unmanaged<nint, float, nint, nint>)(GameMemory.ExeBase + Offsets.GameFunctions.UpdateListWindow))(window, seconds, argument);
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
            if (part.TakeVisible(out bool visible))
                WindowPartRepository.SetVisible(window, part.Name, visible);
            if (part is Label label && label.TakeText(out string text))
                WindowPartRepository.SetText(window, part.Name, MenuService.CleanText(text, severalLines: true));
        }
    }
}
