using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Nightclash.GameApi.Game;
using Nightclash.GameApi.Repositories;
using Nightclash.GameApi.UI;
using Nightclash.Shared;

namespace Nightclash.GameApi.Services;

/// <summary>
/// Opens the mod's menus (UI.Menu) in the game's choice list, one at a time, and brings the answer back.
/// The game side runs once a frame on the game thread (GameThreadService.EveryFrame); Menu and Button code runs on the mod
/// thread, from Update, so a menu's code can use everything a module can.
/// </summary>
public static class MenuService
{
    /// <summary>
    /// A menu waits this long at most for the game's other windows to close.
    /// </summary>
    const long GiveUpMs = 3_000;

    /// <summary>
    /// While the placeholder texts are not found, the search runs again this often (the mod may start before the texts load).
    /// </summary>
    const long FindTextsEveryMs = 500;

    sealed record Request(Menu Menu, Button[] Rows, long AskedMs);

    static readonly Lock Sync = new(); // both threads: everything below down to `closeSent`
    static Request? waiting; // asked for, not open yet
    static Request? shown; // on the screen
    static MenuRepository.Window window; // the one `shown` is in
    static bool closing, closeSent; // `shown` is going away because the mod wants it to: its answer does not count

    static readonly ConcurrentQueue<Action> Answers = new(); // game thread -> mod thread

    static bool ready;
    static volatile nint[]? texts; // the title's placeholder, then the rows'. Found once, they never move
    static long lastFindMs;

    /// <summary>
    /// Startup, after GameThreadService.Init. Throws when the game does not match: then no menu opens, the rest of the mod works.
    /// </summary>
    public static void Init()
    {
        if (ready)
            return;
        if (!GameThreadService.RunsEveryFrame)
            throw new InvalidOperationException("the per-frame hook is not installed");
        MenuRepository.EnsureGameFunctions();
        GameThreadService.EveryFrame = OnFrame;
        ready = true;
        Log.Info("[MENU] ready");
    }

    /// <summary>
    /// Main loop, every tick: runs the code of the chosen rows, and finds the placeholder texts when a menu needs them.
    /// </summary>
    public static void Update()
    {
        // Only the ones there now: an answer may open a menu that fails at once, which adds another.
        for (int left = Answers.Count; left > 0 && Answers.TryDequeue(out Action? answer); left--)
        {
            try
            {
                answer();
            }
            catch (Exception error)
            {
                Log.Error($"[MENU] the menu's own code failed: {error}");
            }
        }

        long now = Environment.TickCount64;
        if (texts is null && waiting is not null && now - lastFindMs >= FindTextsEveryMs)
        {
            lastFindMs = now;
            texts = FindTexts();
        }
    }

    internal static void Open(Menu menu, Button[] rows)
    {
        if (rows.Length == 0)
            throw new InvalidOperationException($"the menu \"{menu.Title}\" has no rows");

        var request = new Request(menu, rows, Environment.TickCount64);
        if (!ready)
        {
            GiveUp(request, "menus are off on this game (see the log's start)");
            return;
        }
        if (menu is Screen && !ScreenService.Ready)
        {
            GiveUp(request, "screens are off on this game (see the log's start)");
            return;
        }
        lock (Sync)
            waiting = request;
    }

    internal static void Close(Menu menu)
    {
        lock (Sync)
        {
            if (waiting?.Menu == menu)
                waiting = null;
            if (shown?.Menu == menu)
                closing = true;
        }
    }

    internal static bool IsOpen(Menu menu)
    {
        lock (Sync)
            return waiting?.Menu == menu || (shown?.Menu == menu && !closing);
    }

    /// <summary>
    /// GAME THREAD, from a list window's own update: runs `write` when that window is a Screen of the mod. It never waits for
    /// the mod thread: when the lock is taken the next frame does it.
    /// </summary>
    internal static unsafe void WithShownScreen(nint gameWindow, delegate*<Screen, nint, void> write)
    {
        if (shown?.Menu is not Screen || !Sync.TryEnter())
            return;
        try
        {
            if (shown?.Menu is Screen screen && !closing && MenuRepository.IsOpen(window))
                write(screen, gameWindow);
        }
        finally
        {
            Sync.Exit();
        }
    }

    /// <summary>
    /// GAME THREAD, once a frame.
    /// </summary>
    static void OnFrame()
    {
        if (waiting is null && shown is null)
            return;

        lock (Sync)
        {
            try
            {
                if (shown is not null)
                    FollowShown();
                if (waiting is not null)
                    TryOpenWaiting();
            }
            catch (Exception error)
            {
                // The game's menu state cannot be read: forget both, so the next menu starts clean.
                foreach (Request request in new[] { shown, waiting }.OfType<Request>())
                    GiveUp(request, error.Message);
                shown = waiting = null;
            }
        }
    }

    static void FollowShown()
    {
        if (MenuRepository.IsOpen(window))
        {
            closing |= waiting is not null; // the next menu takes its place
            if (closing && !closeSent)
            {
                closeSent = true;
                MenuRepository.CloseWindows();
            }
            return;
        }

        Request answered = shown!;
        shown = null;
        int choice = MenuRepository.TakeChoice();
        if (closing)
            return;
        if (answered.Menu is Screen { Appeared: false } screen)
            Log.Error($"[SCREEN] \"{screen.Title}\" closed without a window: the game refused the layout {screen.Layout.FileName}");

        bool chosen = choice >= 1 && choice <= answered.Rows.Length;
        Log.Info($"[MENU] \"{answered.Menu.Title}\": {(chosen ? $"row {choice}, \"{answered.Rows[choice - 1].Text}\"" : "cancelled")}");
        if ((chosen ? answered.Rows[choice - 1].Pressed : answered.Menu.Cancelled) is { } code)
            Answers.Enqueue(code);
    }

    static void TryOpenWaiting()
    {
        Request request = waiting!;
        if (Environment.TickCount64 - request.AskedMs > GiveUpMs)
        {
            waiting = null;
            GiveUp(request, texts is null ? "the game data has no menu texts (build it again)"
                : !MenuRepository.CanOpen() ? $"the game stayed busy (open windows 0x{MenuRepository.OpenWindows():X})"
                : $"menu/{(request.Menu as Screen)?.Layout.FileName}.gfx did not load: is it in the game data? (build it again)");
            return;
        }
        if (shown is not null || texts is not { } found || !MenuRepository.CanOpen())
            return;
        if (request.Menu is Screen unopened && !ScreenService.IsLayoutLoaded(unopened))
            return;

        WriteText(found[0], request.Menu.Title);
        Span<int> rowIds = stackalloc int[request.Rows.Length];
        for (int row = 0; row < rowIds.Length; row++)
        {
            WriteText(found[row + 1], request.Rows[row].Text);
            rowIds[row] = MenuTextIds.FirstRow + row;
        }

        uint openWindows = MenuRepository.OpenWindows();
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        MenuRepository.Window? opened = ScreenService.Ready
            ? ScreenService.Open(request.Menu, MenuTextIds.Title, rowIds)
            : MenuRepository.Open(MenuTextIds.Title, rowIds);
        waiting = null; // only now: if something above threw, OnFrame gives this request up
        if (opened is null)
        {
            GiveUp(request, "the game did not open the window");
            return;
        }

        window = opened.Value;
        shown = request;
        closing = closeSent = false;
        Log.Info($"[MENU] \"{request.Menu.Title}\" open, {request.Rows.Length} rows, {System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds:F1} ms, {Environment.TickCount64 - request.AskedMs} ms after it was asked for (open windows 0x{openWindows:X})");
    }

    static void GiveUp(Request request, string reason)
    {
        Log.Error($"[MENU] \"{request.Menu.Title}\" not shown: {reason}");
        if (request.Menu.Cancelled is { } code)
            Answers.Enqueue(code);
    }

    /// <summary>
    /// '&lt;' and '&gt;' start the game's text tags, so a player's name must not carry them.
    /// </summary>
    internal static string CleanText(string text, bool severalLines = false) => string.Create(text.Length, (text, severalLines), static (units, from) =>
    {
        for (int index = 0; index < units.Length; index++)
            units[index] = from.text[index] switch
            {
                '<' => '‹',
                '>' => '›',
                '\n' when from.severalLines => '\n',
                char unit when char.IsControl(unit) => ' ',
                char unit => unit,
            };
    });

    /// <summary>
    /// Writes a line over a placeholder, cut to fit.
    /// </summary>
    static void WriteText(nint placeholder, string line)
    {
        Span<char> units = stackalloc char[MenuTextIds.Units];
        int length = Math.Min(line.Length, MenuTextIds.Units - 1);
        CleanText(line).AsSpan(0, length).CopyTo(units);
        units[length] = '\0';
        if (!GameMemory.TryWriteBytes(placeholder, MemoryMarshal.AsBytes(units[..(length + 1)])))
            throw new InvalidOperationException("a menu text cannot be written");
    }

    /// <summary>
    /// Null while the game has not loaded them all. Only accepts our own placeholders, never a text of the game.
    /// </summary>
    static nint[]? FindTexts()
    {
        int[] ids = [MenuTextIds.Title, .. Enumerable.Range(MenuTextIds.FirstRow, MenuTextIds.MaxRows)];
        var found = new nint[ids.Length];
        for (int index = 0; index < ids.Length; index++)
        {
            found[index] = TextRepository.FindText(ids[index]);
            if (found[index] == 0 || GameMemory.Read<char>(found[index]) != '_')
                return null;
        }
        return found;
    }
}
