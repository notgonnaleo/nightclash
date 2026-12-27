using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Nightclash.GameApi.Game;
using Nightclash.GameApi.Repositories;
using Nightclash.Shared;

namespace Nightclash.GameApi.UI;

/// <summary>
/// Opens the mod's menus (Menu) in the game's choice list, one at a time, and brings the answer back.
/// The game side runs once a frame on the game thread (GameThread.EveryFrame); Menu and Button code runs on the mod
/// thread, from UpdateMenus, so a menu's code can use everything a module can.
/// </summary>
public static class MenuHost
{
    /// <summary>
    /// One menu asked for: its rows as they were when it was asked for, and when.
    /// </summary>
    private sealed class Request
    {
        /// <summary>
        /// The menu.
        /// </summary>
        public required Menu Menu { get; init; }

        /// <summary>
        /// Its rows, top first.
        /// </summary>
        public required Button[] Rows { get; init; }

        /// <summary>
        /// When it was asked for (Environment.TickCount64).
        /// </summary>
        public required long AskedMs { get; init; }
    }

    private static readonly Lock Sync = new(); // both threads: everything below down to `closeSent`
    private static Request? waiting; // asked for, not open yet
    private static Request? shown; // on the screen
    private static MenuRepository.Window window; // the one `shown` is in
    private static nint listWindow; // the same one, as its own update and its rows know it; 0 until its first update
    private static bool closing, closeSent; // `shown` is going away because the mod wants it to: its answer does not count
    private static string[] shownTexts = []; // what the window has in the rows of `shown`

    private static bool holdingPlayer; // game thread: the player's controls are off

    private static readonly ConcurrentQueue<Action> Answers = new(); // game thread -> mod thread

    private static bool ready;
    private static volatile nint[]? texts; // the title's placeholder, then the rows'. Found once, they never move
    private static long lastFindMs;

    /// <summary>
    /// Startup, after GameThread.InstallFrameHook. Throws when the game does not match: then no menu opens, the rest of the mod works.
    /// </summary>
    public static void InstallMenus()
    {
        if (ready)
            return;
        if (!GameThread.RunsEveryFrame)
            throw new InvalidOperationException("the per-frame hook is not installed");
        if (!MenuRepository.HasKnownGameFunctions())
            throw new InvalidOperationException("the menu functions do not match game 1.03.3");
        GameThread.EveryFrame = OnFrame;
        ready = true;
        Log.Info("[MENU] ready");
    }

    /// <summary>
    /// Main loop, every tick: runs the code of the chosen rows, and finds the placeholder texts when a menu needs them.
    /// </summary>
    public static void UpdateMenus()
    {
        const long FindTextsEveryMs = 500; // while the placeholder texts are not found (the mod may start before they load)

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
        if (texts is null && (waiting is not null || ResultScreenHost.IsWaiting) && now - lastFindMs >= FindTextsEveryMs)
        {
            lastFindMs = now;
            texts = FindTexts();
        }
    }

    internal static void Open(Menu menu, Button[] rows)
    {
        if (rows.Length == 0)
            throw new InvalidOperationException($"the menu \"{menu.Title}\" has no rows");

        var request = new Request { Menu = menu, Rows = rows, AskedMs = Environment.TickCount64 };
        if (!ready)
        {
            GiveUp(request, "menus are off on this game (see the log's start)");
            return;
        }
        if (menu is Screen && !ScreenHost.Ready)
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
    /// GAME THREAD, from a list window's own update: when that window is a menu of the mod, writes the rows whose text changed,
    /// and runs `write` when it is a Screen. It never waits for the mod thread: when the lock is taken the next frame does it.
    /// </summary>
    internal static unsafe void WithShownMenu(nint gameWindow, delegate*<Screen, nint, void> write)
    {
        if (shown is null || !Sync.TryEnter())
            return;
        try
        {
            if (shown is null || closing || !MenuRepository.IsWindowOpen(window))
                return;
            if (listWindow == 0)
                listWindow = gameWindow; // ours: it only opens when no other is
            if (gameWindow != listWindow)
                return;
            for (int row = 0; row < shownTexts.Length; row++)
            {
                string text = shown.Rows[row].Text;
                if (text == shownTexts[row])
                    continue;
                shownTexts[row] = text;
                WriteText(texts![row + 1], text);
                if (!ListWindowRepository.UpdateRowText(gameWindow, row, texts[row + 1]))
                    return; // the log says why
            }
            if (shown.Menu is Screen screen)
                write(screen, gameWindow);
        }
        finally
        {
            Sync.Exit();
        }
    }

    /// <summary>
    /// GAME THREAD, when the player presses a row (from 0) of a list window, which may also be the OK of a message of the game
    /// on top of ours. True when it is a button of the mod that stays open: its code is on its way and the game must not close
    /// the window.
    /// </summary>
    internal static bool PressStayingButton(nint gameWindow, int row)
    {
        lock (Sync)
        {
            if (shown is null || closing || gameWindow != listWindow || !MenuRepository.IsWindowOpen(window) || row < 0 || row >= shown.Rows.Length)
                return false;
            Button button = shown.Rows[row];
            if (!button.StaysOpen)
                return false;
            Log.Info($"[MENU] \"{shown.Menu.Title}\": row {row + 1}, \"{button.Text}\", stays open");
            if (button.Pressed is { } code)
                Answer(code);
            return true;
        }
    }

    /// <summary>
    /// Runs it on the mod thread, in the next Update.
    /// </summary>
    internal static void Answer(Action code) => Answers.Enqueue(code);

    /// <summary>
    /// GAME THREAD, once a frame.
    /// </summary>
    private static void OnFrame()
    {
        ResultScreenHost.OnFrame();
        if (waiting is null && shown is null && !holdingPlayer)
            return;

        lock (Sync)
        {
            try
            {
                if (shown is not null)
                    FollowShown();
                if (waiting is not null)
                    TryOpenWaiting();
                HoldPlayer(shown is not null);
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

    /// <summary>
    /// The game lets the player walk with this window open, and the keys typed in a text would make it act. Written every frame:
    /// the player may be another object after a loading screen.
    /// </summary>
    private static void HoldPlayer(bool hold)
    {
        if (hold || holdingPlayer)
        {
            try
            {
                if (PlayerRepository.GetPlayer(0) is { } localPlayer)
                    PlayerRepository.UpdateControlsEnabled(localPlayer, enabled: !hold);
            }
            catch (InvalidOperationException)
            {
                // the players cannot be read during a loading screen: the next frame writes it again
            }
        }
        holdingPlayer = hold;
    }

    private static void FollowShown()
    {
        if (MenuRepository.IsWindowOpen(window))
        {
            closing |= waiting is not null; // the next menu takes its place
            if (closing && !closeSent)
            {
                closeSent = true;
                MenuRepository.CloseAllWindows();
            }
            return;
        }

        Request answered = shown!;
        shown = null;
        int choice = MenuRepository.TakeChosenRow();
        if (closing)
            return;
        if (answered.Menu is Screen { Appeared: false } screen)
            Log.Error($"[SCREEN] \"{screen.Title}\" closed without a window: the game refused the layout {screen.Layout.FileName}");

        bool chosen = choice >= 1 && choice <= answered.Rows.Length;
        Log.Info($"[MENU] \"{answered.Menu.Title}\": {(chosen ? $"row {choice}, \"{answered.Rows[choice - 1].Text}\"" : "cancelled")}");
        if ((chosen ? answered.Rows[choice - 1].Pressed : answered.Menu.Cancelled) is { } code)
            Answer(code);
    }

    private static void TryOpenWaiting()
    {
        const long GiveUpMs = 3_000; // a menu waits this long at most for the game's other windows to close

        Request request = waiting!;
        if (Environment.TickCount64 - request.AskedMs > GiveUpMs)
        {
            waiting = null;
            GiveUp(request, texts is null ? "the game data has no menu texts (build it again)"
                : !MenuRepository.CanOpenWindow() ? $"the game stayed busy (open windows 0x{MenuRepository.GetOpenWindows():X})"
                : $"menu/{(request.Menu as Screen)?.Layout.FileName}.gfx did not load: is it in the game data? (build it again)");
            return;
        }
        if (shown is not null || texts is null || !MenuRepository.CanOpenWindow())
            return;
        if (request.Menu is Screen unopened && !ScreenHost.IsLayoutLoaded(unopened))
            return;

        Span<int> rowIds = stackalloc int[request.Rows.Length];
        string[] rowTexts = [.. request.Rows.Select(button => button.Text)];
        WriteTexts(request.Menu.Title, rowTexts, rowIds);

        uint openWindows = MenuRepository.GetOpenWindows();
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        MenuRepository.Window? opened = ScreenHost.Ready
            ? ScreenHost.Open(request.Menu, MenuTextIds.Title, rowIds)
            : MenuRepository.OpenChoiceList(MenuTextIds.Title, rowIds);
        waiting = null; // only now: if something above threw, OnFrame gives this request up
        if (opened is null)
        {
            GiveUp(request, "the game did not open the window");
            return;
        }

        window = opened.Value;
        listWindow = 0;
        shown = request;
        shownTexts = rowTexts;
        closing = closeSent = false;
        Log.Info($"[MENU] \"{request.Menu.Title}\" open, {request.Rows.Length} rows, {System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds:F1} ms, {Environment.TickCount64 - request.AskedMs} ms after it was asked for (open windows 0x{openWindows:X})");
    }

    /// <summary>
    /// GAME THREAD, just before a list opens. Writes the title and the rows where the game reads them and puts the rows' text ids in
    /// `rowIds`. False while the game has not loaded those texts.
    /// </summary>
    internal static bool WriteTexts(string title, string[] rowTexts, Span<int> rowIds)
    {
        nint[]? found = texts;
        if (found == null)
        {
            return false;
        }

        WriteText(found[0], title);
        for (int row = 0; row < rowTexts.Length; row++)
        {
            WriteText(found[row + 1], rowTexts[row]);
            rowIds[row] = MenuTextIds.FirstRow + row;
        }
        return true;
    }

    private static void GiveUp(Request request, string reason)
    {
        Log.Error($"[MENU] \"{request.Menu.Title}\" not shown: {reason}");
        if (request.Menu.Cancelled is { } code)
            Answer(code);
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
    private static void WriteText(nint placeholder, string line)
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
    private static nint[]? FindTexts()
    {
        int[] ids = [MenuTextIds.Title, .. Enumerable.Range(MenuTextIds.FirstRow, MenuTextIds.MaxRows)];
        var found = new nint[ids.Length];
        for (int index = 0; index < ids.Length; index++)
        {
            found[index] = TextRepository.GetTextAddress(ids[index]);
            if (found[index] == 0 || GameMemory.Read<char>(found[index]) != '_')
                return null;
        }
        return found;
    }
}
