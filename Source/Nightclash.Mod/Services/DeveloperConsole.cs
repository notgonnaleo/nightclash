using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Nightclash.Mod.Modules;
using Nightclash.Mod.Network;

namespace Nightclash.Mod.Services;

/// <summary>Interactive Win32 developer console owned by the game window.</summary>
internal static partial class DeveloperConsole
{
    const int ToggleKey = 0xC0; // OEM grave/tilde on a US layout
    const int MaxLines = 500;
    const int MaxHistory = 64;
    const int MaxInput = 2048;
    const uint KeyDown = 0x0100;
    const uint CloseMessage = 0x0010;
    const string WindowClass = "Nightclash.DeveloperConsole";
    const uint PanelStyle = 0x82CC0000; // WS_POPUP | WS_CLIPCHILDREN | WS_CAPTION | WS_SYSMENU | WS_THICKFRAME
    const int Padding = 12;
    const int HeaderHeight = 32;
    const int InputHeight = 28;
    const uint PanelColor = 0x00201815;
    const uint OutputColor = 0x001A1310;
    const uint InputColor = 0x002C231D;
    const uint TextColor = 0x00F2E8DE;
    const uint AccentColor = 0x008EDAF2;

    static readonly Queue<string> scrollback = new();
    static readonly List<string> history = [];
    static readonly ConsoleCommands commands = new(Print);
    static GameModule? currentGame;
    static GameSnapshot currentSnapshot = new GameSnapshot();
    static nint owner, panel, header, output, prompt, input;
    static nint panelBrush, outputBrush, inputBrush;
    static nint bodyFont, headerFont, windowInstance;
    static int savedWidth, savedHeight;
    static Point savedOffset = new() { X = 16, Y = 16 };
    static bool toggleWasDown, dirty;
    static int historyIndex;
    static string draft = "";

    static DeveloperConsole()
    {
        commands.Register("help", "List commands and controls", args =>
        {
            string prefix = args.FirstOrDefault() ?? "";
            Print("COMMANDS");
            commands.ListCommands(prefix);
            Print("\nVARIABLES");
            commands.ListVariables(prefix);
            Print("\nKEYBOARD\nGrave / F8   Toggle     Esc   Close     Enter      Run\nUp / Down    History    Tab   Complete  PgUp/PgDn  Scroll");
        });
        commands.Register("cmdlist", "List commands matching an optional prefix", args => commands.ListCommands(args.FirstOrDefault() ?? ""));
        commands.Register("cvarlist", "List variables matching an optional prefix", args => commands.ListVariables(args.FirstOrDefault() ?? ""));
        commands.Register("alias", "List aliases or define alias name \"command; command\"", commands.Alias);
        commands.Register("wait", "Resume the command buffer on the next console update", _ => { });
        commands.Register("echo", "Print text", args => Print(string.Join(' ', args)));
        commands.Register("clear", "Clear console output", _ => { scrollback.Clear(); dirty = true; });
        commands.Register("hideconsole", "Return keyboard focus to the game", _ => Close());
        commands.Register("status", "Print player, session, matchmaking, and Arena state", _ =>
        {
            if (currentGame is { } game)
                Print(BuildText(game, currentSnapshot));
        });
        commands.Register("pos", "Print local map and world coordinates, and where the player is on the island's walkable grid", _ =>
        {
            Player? local = currentSnapshot.Local;
            Print(local is null ? "Local player unavailable." : $"{FormatPosition(local)}\n{IslandMapService.Describe(local)}");
        });
        commands.Register("kill", "Kill a player at once with the game's own forced death: kill [slot] (0 = this game's player, the default)", args =>
        {
            int slot = args.Length == 1 && int.TryParse(args[0], out int typed) ? typed : 0;
            // A game function: it must run on the game thread, or the game crashes.
            GameThread.Enqueue(() =>
            {
                if (PlayerRepository.GetPlayer(slot) is { } player)
                    PlayerRepository.KillPlayer(player);
            });
        });
        commands.Register("net", "Print the messages between the mods: own Steam id, players heard, counters", _ => Print(MessageBus.Describe()));
        commands.Register("api", "Print our API's state: on or off, answered / failed, next try, the last heartbeat", _ =>
            Print($"{Api.ApiClient.Describe()}\n{PresenceModule.Describe()}"));
        commands.Register("ultrawide", "Print the ultrawide fix (no 16:9 black bars), or set it: ultrawide on | off", args =>
            Print(args.FirstOrDefault() switch
            {
                "on" => UltrawideService.Set(on: true),
                "off" => UltrawideService.Set(on: false),
                _ => UltrawideService.Describe(),
            }));
        commands.Register("score", "Print the K/D scoreboard: the count, then what the pause menu's Status page shows", _ =>
            Print($"{ScoreboardModule.Describe()}\n{StatusPageRepository.Describe()}"));
        commands.Register("killfeed", "Print the killfeed: lines shown, the last one, the names read", _ => Print(KillFeedModule.Describe()));
        commands.Register("net_test", "Send a test message to every other player: net_test <number>", args =>
        {
            if (args.Length != 1 || !uint.TryParse(args[0], out uint number))
            {
                Print("Usage: net_test <number>");
                return;
            }
            Print(MessageBus.Publish(MessageBus.Topics.Test, 1, number)
                ? $"Queued {number}: the other games log \"[NET] test message\" (net shows the sends)."
                : "Not sent: the network queue is full (see net).");
        });
        commands.Register("menu_test", "Open a test menu in the game's own window (closes the console)", _ =>
        {
            Close(); // the game only reads the keyboard while its window has the focus
            MenuTest.OpenAfterConsole();
        });
        commands.Register("screen_test", "Open a made-up match room with the mod's own layout (closes the console)", _ =>
        {
            Close();
            ScreenTest.OpenAfterConsole();
        });
        RoomCommands.Register(commands, Print);
        commands.Register("logs", "Print recent Nightclash log messages", _ =>
        {
            foreach (string line in Log.Recent())
                Print(line);
        });

        commands.Register("clock", "Print the expedition clock, or set it: clock hh:mm[:ss] | day1end | circle | night | end", args =>
        {
            if (currentGame is { } game)
                Print(RunClock(args));
        });
        commands.Register("br", "Print the Battle Royale rules' state", _ =>
        {
            if (currentGame is { } game)
                Print($"{BattleRoyaleModule.Describe()}, {BattleRoyaleRespawnModule.Describe()}, {BattleRoyaleEndModule.Describe()}, {BattleRoyaleDifficultyModule.Describe()}, {BattleRoyaleCombatModule.Describe()}, {BattleRoyaleLootModule.Describe()}, {BattleRoyaleSpectateModule.Describe()}");
        });
        commands.Register("mm_search", "Search as Commence on a card does, or stop: mm_search br | arena | ffa [1 | 2 | 3 players per team]", args =>
        {
            if (args.Length is < 1 or > 2 || args[0] is not ("br" or "arena" or "ffa") ||
                (args.Length == 2 && args[1] is not ("1" or "2" or "3")))
            {
                Print("Usage: mm_search br | arena | ffa [1 | 2 | 3]");
                return;
            }
            MatchmakingModule.SearchFromConsole(args[0], args.Length == 2 ? int.Parse(args[1]) : 1);
        });
        commands.RegisterVariable("mm_need",() => MatchmakingModule.NeedOverride.ToString(), value =>
        {
            // Players per queue match for a test on a few instances (0 = two teams: 2 Solo, 4 Duo, 6 Trio). Every game must use the
            // same value: it is part of the queue's search filter. Takes effect on the next search. In a Free-for-All it is the most
            // players (3 to 6), with which the match starts at once.
            if (!int.TryParse(value, out int players) || players is < 0 or > 6 || players == 1)
                return false;
            MatchmakingModule.NeedOverride = players;
            return true;
        });
        commands.RegisterVariable("br_enemy_hp",() => BattleRoyaleDifficultyModule.EnemyHpPercent.ToString(), value =>
        {
            if (!int.TryParse(value, out int percent) || percent is < 10 or > 300)
                return false;
            BattleRoyaleDifficultyModule.EnemyHpPercent = percent;
            return true;
        });
        commands.RegisterVariable("br_hawk_secs", () => BattleRoyaleRespawnModule.RideHoldSeconds.ToString(), value =>
        {
            if (!int.TryParse(value, out int seconds) || seconds < 0)
                return false;
            BattleRoyaleRespawnModule.RideHoldSeconds = seconds;
            return true;
        });
        commands.RegisterVariable("br_day1_secs", () => BattleRoyaleModule.Day1Seconds.ToString(), value =>
        {
            if (!int.TryParse(value, out int seconds) || seconds < 0)
                return false;
            BattleRoyaleModule.Day1Seconds = seconds;
            return true;
        });
        commands.RegisterVariable("br_day2_secs", () => BattleRoyaleModule.Day2Seconds.ToString(), value =>
        {
            if (!int.TryParse(value, out int seconds) || seconds < 0)
                return false;
            BattleRoyaleModule.Day2Seconds = seconds;
            return true;
        });
        commands.RegisterVariable("br_dm_hold_secs", () => BattleRoyaleModule.DeathmatchHoldSeconds.ToString(), value =>
        {
            if (!int.TryParse(value, out int seconds) || seconds < 0)
                return false;
            BattleRoyaleModule.DeathmatchHoldSeconds = seconds;
            return true;
        });
        commands.RegisterVariable("br_dm_close_secs", () => BattleRoyaleModule.DeathmatchCloseSeconds.ToString(), value =>
        {
            if (!int.TryParse(value, out int seconds) || seconds < 0)
                return false;
            BattleRoyaleModule.DeathmatchCloseSeconds = seconds;
            return true;
        });
        commands.RegisterVariable("con_history", () => MaxHistory.ToString(), _ => false);
        commands.RegisterVariable("con_lines", () => MaxLines.ToString(), _ => false);
        commands.RegisterVariable("con_echo", () => echo ? "1" : "0", value =>
        {
            if (value is not ("0" or "1"))
                return false;
            echo = value == "1";
            return true;
        });
        Print("Nightclash console. Type help for commands.");
    }

    internal static nint DisplayWindow => panel != 0 ? panel : KeyboardService.FocusedWindow();

    static bool echo = true;

    public static void Update(GameModule game, GameSnapshot snapshot)
    {
        currentGame = game;
        currentSnapshot = snapshot;
        nint focused = KeyboardService.FocusedWindow();
        bool down = KeyboardService.IsPhysicallyDown(ToggleKey) || KeyboardService.IsPhysicallyDown(KeyboardService.F8);
        bool toggle = down && !toggleWasDown && focused != 0;
        toggleWasDown = down;

        if (toggle && panel == 0)
            Open(focused);
        else if (toggle && focused == owner)
            Focus();

        while (panel != 0 && PeekMessage(out Message message, panel, 0, 0, 1) != 0)
        {
            if (message.Id == CloseMessage && message.Window == panel)
                Close();
            else if (message.Id != KeyDown || !HandleKey(message))
            {
                TranslateMessage(in message);
                DispatchMessage(in message);
            }
        }

        if (closeRequested)
            Close();

        commands.Execute();
        if (panel != 0 && dirty)
        {
            bool following = SendMessage(output, 0x00CE, 0, 0).ToInt64() + visibleLines >= lastLineCount;
            nint firstLine = SendMessage(output, 0x00CE, 0, 0); // EM_GETFIRSTVISIBLELINE
            SetWindowText(output, string.Join("\r\n", scrollback));
            lastLineCount = SendMessage(output, 0x00BA, 0, 0).ToInt64(); // EM_GETLINECOUNT
            if (following)
            {
                SendMessage(output, 0x00B1, -1, -1); // EM_SETSEL
                SendMessage(output, 0x00B7, 0, 0);   // EM_SCROLLCARET
            }
            else
                SendMessage(output, 0x00B6, 0, firstLine); // EM_LINESCROLL
            dirty = false;
        }
    }

    static int visibleLines;
    static long lastLineCount;

    static bool HandleKey(Message message)
    {
        nuint key = message.WParam;
        switch (key)
        {
            case 0x1B: // Escape
                Close();
                return true;
            case ToggleKey:
            case KeyboardService.F8:
                if ((message.LParam & (1 << 30)) == 0)
                    Close();
                return true;
            case 0x21: // Page Up
            case 0x22: // Page Down
                SendMessage(output, 0x00B5, key == 0x21 ? 2 : 3, 0); // EM_SCROLL
                return true;
        }

        if (message.Window != input && key is not (0x26 or 0x28))
            return false;

        string value;
        switch (key)
        {
            case 0x0D: // Enter
                value = ReadInput().Trim();
                if (value.Length != 0)
                {
                    if (history.Count == 0 || history[^1] != value)
                    {
                        if (history.Count == MaxHistory)
                            history.RemoveAt(0);
                        history.Add(value);
                    }
                    if (echo)
                        Print($"] {value}");
                    commands.Enqueue(value);
                }
                historyIndex = history.Count;
                draft = "";
                SetInput("");
                return true;
            case 0x26: // Up
                SetFocus(input);
                if (historyIndex == history.Count)
                    draft = ReadInput();
                if (historyIndex > 0)
                    SetInput(history[--historyIndex]);
                return true;
            case 0x28: // Down
                SetFocus(input);
                if (historyIndex < history.Count)
                    SetInput(++historyIndex == history.Count ? draft : history[historyIndex]);
                return true;
            case 0x09: // Tab
                value = ReadInput().TrimStart();
                if (value.Any(char.IsWhiteSpace))
                    return true;
                string[] matches = commands.Complete(value);
                if (matches.Length == 1)
                    SetInput(matches[0] + " ");
                else if (matches.Length > 1)
                {
                    string prefix = matches[0];
                    while (!matches[^1].StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                        prefix = prefix[..^1];
                    SetInput(prefix);
                    Print(string.Join("  ", matches));
                }
                return true;
            default:
                return false;
        }
    }

    static unsafe string ReadInput()
    {
        char* buffer = stackalloc char[MaxInput + 1];
        int length = GetWindowText(input, buffer, MaxInput + 1);
        return new string(buffer, 0, length);
    }

    static void SetInput(string value)
    {
        SetWindowText(input, value);
        SendMessage(input, 0x00B1, value.Length, value.Length);
    }

    static void Print(string text)
    {
        foreach (string line in text.TrimEnd('\r', '\n').Split('\n'))
        {
            if (scrollback.Count == MaxLines)
                scrollback.Dequeue();
            scrollback.Enqueue(line.TrimEnd('\r'));
        }
        dirty = true;
    }

    static unsafe void Open(nint gameWindow)
    {
        owner = gameWindow;
        if (GetClientRect(owner, out Rect client) == 0 || client.Right < 320 || client.Bottom < 240)
            throw new InvalidOperationException("Game window is too small for the console.");
        int width = Math.Min(client.Right - 32, savedWidth == 0 ? 880 : savedWidth);
        int height = Math.Min(client.Bottom - 32, savedHeight == 0 ? client.Bottom / 2 : savedHeight);
        Point origin = new()
        {
            X = Math.Clamp(savedOffset.X, 0, client.Right - width),
            Y = Math.Clamp(savedOffset.Y, 0, client.Bottom - height),
        };
        if (ClientToScreen(owner, ref origin) == 0)
            throw new InvalidOperationException("Cannot locate the game window.");

        RegisterPanelClass();
        panel = CreateWindowEx(0x80, WindowClass, "Nightclash Console", PanelStyle,
            origin.X, origin.Y, width, height, owner, 0, windowInstance, 0);
        if (panel == 0)
            throw new Win32Exception(Marshal.GetLastPInvokeError());

        // Native edit controls give the console selection, clipboard, caret, and scrollback.
        header = CreateWindowEx(0, "STATIC", "Command console    ·    Type help for commands", 0x50000200, 0, 0, 0, 0, panel, 0, 0, 0);
        output = CreateWindowEx(0, "EDIT", "", 0x50200844, 0, 0, 0, 0, panel, 0, 0, 0);
        prompt = CreateWindowEx(0, "STATIC", ">", 0x50000200, 0, 0, 0, 0, panel, 0, 0, 0);
        input = CreateWindowEx(0, "EDIT", "", 0x50000080, 0, 0, 0, 0, panel, 0, 0, 0);
        if (output == 0 || input == 0 || header == 0 || prompt == 0)
            throw new Win32Exception(Marshal.GetLastPInvokeError());

        panelBrush = CreateSolidBrush(PanelColor);
        outputBrush = CreateSolidBrush(OutputColor);
        inputBrush = CreateSolidBrush(InputColor);
        if (panelBrush == 0 || outputBrush == 0 || inputBrush == 0 ||
            SetWindowSubclass(panel, &WindowProcedure, 1, 0) == 0)
            throw new InvalidOperationException("Could not apply the console theme.");

        int enabled = 1;
        DwmSetWindowAttribute(panel, 20 /* DWMWA_USE_IMMERSIVE_DARK_MODE */, in enabled, sizeof(int));
        SetWindowTheme(output, "DarkMode_Explorer", null);

        uint dpi = GetDpiForWindow(panel);
        int fontHeight = -Math.Max(16, (int)(16 * dpi / 96));
        bodyFont = CreateFont(fontHeight, 0, 0, 0, 400, 0, 0, 0, 1, 0, 0, 5, 0, "Consolas");
        headerFont = CreateFont(fontHeight, 0, 0, 0, 600, 0, 0, 0, 1, 0, 0, 5, 0, "Segoe UI");
        nint fallback = GetStockObject(17); // DEFAULT_GUI_FONT
        SendMessage(header, 0x0030, headerFont == 0 ? fallback : headerFont, 1);
        SendMessage(output, 0x0030, bodyFont == 0 ? fallback : bodyFont, 1); // WM_SETFONT
        SendMessage(prompt, 0x0030, bodyFont == 0 ? fallback : bodyFont, 1);
        SendMessage(input, 0x0030, bodyFont == 0 ? fallback : bodyFont, 1);
        SendMessage(input, 0x00C5, MaxInput, 0); // EM_SETLIMITTEXT
        SendMessage(input, 0x00D3, 3, 8 | (8 << 16)); // EM_SETMARGINS
        SendMessage(output, 0x00D3, 3, 8 | (8 << 16));
        Layout(panel);
        lastLineCount = 0;
        historyIndex = history.Count;
        draft = "";
        dirty = true;
        ShowWindow(panel, 5);
        Focus();
        commands.Enqueue("status");
    }

    static unsafe void RegisterPanelClass()
    {
        if (windowInstance != 0)
            return;

        nint instance = GetModuleHandle(null);
        nint user32 = GetModuleHandle("user32.dll");
        fixed (char* className = WindowClass)
        {
            WindowClassInfo info = new()
            {
                Size = (uint)sizeof(WindowClassInfo),
                Instance = instance,
                Procedure = NativeLibrary.GetExport(user32, "DefWindowProcW"),
                Cursor = LoadCursor(0, 32512), // IDC_ARROW
                ClassName = className,
            };
            if (RegisterClassEx(in info) == 0)
                throw new Win32Exception(Marshal.GetLastPInvokeError());
        }
        windowInstance = instance;
    }

    static void Layout(nint window)
    {
        if (GetClientRect(window, out Rect bounds) == 0)
            return;

        int width = Math.Max(1, bounds.Right - Padding * 2);
        int inputTop = Math.Max(HeaderHeight + 4, bounds.Bottom - Padding - InputHeight);
        int outputHeight = inputTop - HeaderHeight - 6;
        MoveWindow(header, Padding, 0, width, HeaderHeight, 1);
        MoveWindow(output, Padding, HeaderHeight, width, Math.Max(1, outputHeight), 1);
        MoveWindow(prompt, Padding, inputTop, 18, InputHeight, 1);
        MoveWindow(input, Padding + 18, inputTop, Math.Max(1, width - 18), InputHeight, 1);
        visibleLines = Math.Max(1, outputHeight / 18);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    static unsafe nint WindowProcedure(nint window, uint message, nint wParam, nint lParam, nuint id, nuint data)
    {
        switch (message)
        {
            case CloseMessage:
                // Queue closure for the owning loop, including WM_CLOSE sent by the title-bar button.
                closeRequested = true;
                return 0;
            case 0x0005: // WM_SIZE
                Layout(window);
                break;
            case 0x0024: // WM_GETMINMAXINFO
                ((Point*)lParam)[3] = new Point { X = 300, Y = 180 };
                return 0;
            case 0x0014: // WM_ERASEBKGND
                if (GetClientRect(window, out Rect bounds) != 0)
                    FillRect(wParam, in bounds, panelBrush);
                return 1;
            case 0x0133: // WM_CTLCOLOREDIT
            case 0x0138: // WM_CTLCOLORSTATIC (also sent by the read-only output)
                SetTextColor(wParam, lParam == header || lParam == prompt ? AccentColor : TextColor);
                uint background = lParam == output ? OutputColor : lParam == input ? InputColor : PanelColor;
                SetBkColor(wParam, background);
                return lParam == output ? outputBrush : lParam == input ? inputBrush : panelBrush;
        }

        return DefSubclassProc(window, message, wParam, lParam);
    }

    static bool closeRequested;

    static void Focus()
    {
        if (SetForegroundWindow(panel) != 0)
            ClipCursor(0);
        SetFocus(input);
    }

    public static void Close()
    {
        if (panel == 0)
            return;
        nint game = owner;
        bool restoreFocus = KeyboardService.FocusedWindow() == panel;
        if (GetWindowRect(panel, out Rect bounds) != 0)
        {
            savedWidth = bounds.Right - bounds.Left;
            savedHeight = bounds.Bottom - bounds.Top;
            Point relative = new() { X = bounds.Left, Y = bounds.Top };
            if (ScreenToClient(game, ref relative) != 0)
                savedOffset = relative;
        }
        DestroyWindow(panel);
        panel = owner = header = output = prompt = input = 0;
        DeleteObject(panelBrush);
        DeleteObject(outputBrush);
        DeleteObject(inputBrush);
        panelBrush = outputBrush = inputBrush = 0;
        DeleteObject(bodyFont);
        DeleteObject(headerFont);
        bodyFont = headerFont = 0;
        closeRequested = false;
        if (restoreFocus)
            SetForegroundWindow(game);
    }
    static string BuildText(GameModule game, GameSnapshot snapshot)
    {
        List<Player> players = snapshot.Players;
        var text = new StringBuilder();
        text.AppendLine($"Nightclash   |   Game {game.FileVersion}");
        text.AppendLine($"Mode: {MatchModeModule.Current}   |   Commence: {CommenceService.CurrentPhase}");

        Player? local = snapshot.Local;
        if (local is null)
        {
            text.AppendLine("Local player unavailable (menu or loading)");
        }
        else
        {
            GameLobby? gameLobbyNow = GameLobbyRepository.GetGameLobby();
            bool held = gameLobbyNow?.IsHeld == true;
            int members = gameLobbyNow?.MemberCount ?? 0;
            text.AppendLine($"Session: {snapshot.Role}   |   Game lobby: {(held ? members.ToString() : "not held")}");
            text.AppendLine($"Map: 0x{local.MapId:X8}   |   {(local.IsInArena ? "Arena" : local.IsPlayerAtRoundtable ? "Roundtable" : "Expedition")}");
            text.AppendLine(FormatPosition(local));
            if (local.IsPlayerAtRoundtable)
                text.AppendLine($"Loadouts: {LoadoutModule.DebugStatus}");
        }

        var (queue, gameLobby) = MatchmakingModule.DebugLobbies;
        text.AppendLine($"Matchmaking: {MatchmakingModule.DebugStatus}");
        if (queue != 0 || gameLobby != 0)
            text.AppendLine($"Steam lobbies   Queue {queue}   Game {gameLobby}");
        text.AppendLine($"Arena entry: {ArenaModule.DebugStatus}   |   Round: {ArenaRoundModule.DebugStatus}");

        text.Append($"Players: {players.Count}");
        foreach (Player player in players)
        {
            text.AppendLine();
            text.Append($"  Slot {player.Slot}{(player.IsLocalPlayer ? " (you)" : "")}   {player.Team}   HP {player.HealthPoints}/{player.MaxHealthPoints}");
        }

        return text.ToString();
    }

    static string FormatPosition(Player local) =>
        FormattableString.Invariant($"Map 0x{local.MapId:X8}   X {local.Position.X:F3}   Y {local.Position.Y:F3}   Z {local.Position.Z:F3}");

    /// <summary>
    /// Named clock times (PlayAreaCreateCommonParam row 0: first circle 12:30, final circle 20:24 to 24:00; the night events
    /// start at 23:59, MEMORY_MAP §16). day1end is just before the Battle Royale's end of the free Day 1 (11:50).
    /// </summary>
    static readonly Dictionary<string, ClockTime> ClockPresets = new(StringComparer.OrdinalIgnoreCase)
    {
        ["day1end"] = new ClockTime { Hour = 11, Minute = 49, Second = 50 },
        ["circle"] = new ClockTime { Hour = 20, Minute = 20, Second = 0 },
        ["night"] = new ClockTime { Hour = 22, Minute = 55, Second = 0 },
        ["end"] = new ClockTime { Hour = 23, Minute = 58, Second = 30 },
    };

    /// <summary>
    /// Console `clock`: print the clock, or ask the game for another time. In a session only the host's time is sent to the
    /// others, so set it on the host.
    /// </summary>
    static string RunClock(string[] args)
    {
        NightTide? clock = NightTideRepository.GetNightTide();
        if (clock is null)
            return "No expedition clock (only in an expedition).";
        if (args.Length == 0)
            return FormattableString.Invariant($"Clock {clock.Time.Text}   speed {clock.ClockSpeed:F1}   radius {clock.CircleRadius:F1} m");

        if (!ClockPresets.TryGetValue(args[0], out ClockTime time) && !TryParseClockTime(args[0], out time))
            return $"Expected hh:mm, hh:mm:ss or one of {string.Join(", ", ClockPresets.Keys)}.";
        if (!NightTideRepository.RequestClockTime(time))
            return "The game has not taken the last time yet.";

        Log.Info($"[CONSOLE] clock {clock.Time.Text} -> {time.Text} asked");
        return $"Clock {clock.Time.Text} -> {time.Text} asked.";
    }

    /// <summary>
    /// A clock time typed in the console: "hh:mm" or "hh:mm:ss".
    /// </summary>
    static bool TryParseClockTime(string text, out ClockTime time)
    {
        time = default;
        string[] parts = text.Split(':');
        if (parts.Length is not (2 or 3))
            return false;

        int[] values = new int[3];
        for (int i = 0; i < parts.Length; i++)
        {
            if (!int.TryParse(parts[i], out values[i]))
                return false;
        }

        if (values[0] is < 0 or > 23 || values[1] is < 0 or > 59 || values[2] is < 0 or > 59)
            return false;

        time = new ClockTime { Hour = values[0], Minute = values[1], Second = values[2] };
        return true;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Point { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    struct Rect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    unsafe struct WindowClassInfo
    {
        public uint Size, Style;
        public nint Procedure;
        public int ClassExtra, WindowExtra;
        public nint Instance, Icon, Cursor, Background;
        public char* MenuName, ClassName;
        public nint SmallIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Message
    {
        public nint Window;
        public uint Id;
        public nuint WParam;
        public nint LParam;
        public uint Time;
        public Point Position;
        public uint Private;
    }

    [LibraryImport("user32", EntryPoint = "CreateWindowExW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial nint CreateWindowEx(uint exStyle, string className, string title, uint style, int x, int y,
        int width, int height, nint parent, nint menu, nint instance, nint parameter);

    [LibraryImport("user32", EntryPoint = "SetWindowTextW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SetWindowText(nint window, string text);

    [LibraryImport("user32", EntryPoint = "SendMessageW")]
    private static partial nint SendMessage(nint window, uint message, nint wParam, nint lParam);

    [LibraryImport("user32")]
    private static partial int ShowWindow(nint window, int command);

    [LibraryImport("user32")]
    private static partial int DestroyWindow(nint window);

    [LibraryImport("user32")]
    private static partial int GetClientRect(nint window, out Rect rect);

    [LibraryImport("user32")]
    private static partial int ClientToScreen(nint window, ref Point point);

    [LibraryImport("user32", EntryPoint = "PeekMessageW")]
    private static partial int PeekMessage(out Message message, nint window, uint min, uint max, uint remove);

    [LibraryImport("user32", EntryPoint = "DispatchMessageW")]
    private static partial nint DispatchMessage(in Message message);

    [LibraryImport("gdi32")]
    private static partial nint GetStockObject(int index);

    [LibraryImport("user32", EntryPoint = "GetWindowTextW")]
    private static unsafe partial int GetWindowText(nint window, char* text, int capacity);

    [LibraryImport("user32")]
    private static partial int SetForegroundWindow(nint window);

    [LibraryImport("user32")]
    private static partial nint SetFocus(nint window);

    [LibraryImport("user32")]
    private static partial int TranslateMessage(in Message message);

    [LibraryImport("user32")]
    private static partial int GetWindowRect(nint window, out Rect rect);

    [LibraryImport("user32")]
    private static partial int MoveWindow(nint window, int x, int y, int width, int height, int repaint);

    [LibraryImport("user32")]
    private static partial int FillRect(nint dc, in Rect rect, nint brush);

    [LibraryImport("gdi32")]
    private static partial nint CreateSolidBrush(uint color);

    [LibraryImport("gdi32")]
    private static partial int DeleteObject(nint handle);

    [LibraryImport("gdi32")]
    private static partial uint SetTextColor(nint dc, uint color);

    [LibraryImport("gdi32")]
    private static partial uint SetBkColor(nint dc, uint color);

    [LibraryImport("comctl32")]
    private static unsafe partial int SetWindowSubclass(nint window,
        delegate* unmanaged[Stdcall]<nint, uint, nint, nint, nuint, nuint, nint> procedure, nuint id, nuint data);

    [LibraryImport("comctl32")]
    private static partial nint DefSubclassProc(nint window, uint message, nint wParam, nint lParam);

    [LibraryImport("dwmapi")]
    private static partial int DwmSetWindowAttribute(nint window, uint attribute, in int value, uint size);

    [LibraryImport("uxtheme", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SetWindowTheme(nint window, string? subAppName, string? subIdList);

    [LibraryImport("user32", EntryPoint = "RegisterClassExW", SetLastError = true)]
    private static partial ushort RegisterClassEx(in WindowClassInfo info);

    [LibraryImport("user32", EntryPoint = "LoadCursorW")]
    private static partial nint LoadCursor(nint instance, nint name);

    [LibraryImport("kernel32", EntryPoint = "GetModuleHandleW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint GetModuleHandle(string? moduleName);

    [LibraryImport("user32")]
    private static partial uint GetDpiForWindow(nint window);

    [LibraryImport("user32")]
    private static partial int ScreenToClient(nint window, ref Point point);

    [LibraryImport("user32")]
    private static partial int ClipCursor(nint rect);

    [LibraryImport("gdi32", EntryPoint = "CreateFontW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateFont(int height, int width, int escapement, int orientation, int weight,
        uint italic, uint underline, uint strikeout, uint charset, uint outputPrecision, uint clipPrecision,
        uint quality, uint pitchAndFamily, string face);
}
