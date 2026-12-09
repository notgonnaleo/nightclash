using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Nightclash.Mod.Game;
using Nightclash.Mod.Models;
using Nightclash.Mod.Modules;
using Nightclash.Mod.Repositories;

namespace Nightclash.Mod.Services;

/// <summary>A read-only, click-through panel owned by the game window. All calls run on the mod thread.</summary>
internal static partial class DebugOverlay
{
    const uint ExtendedStyle = 0x080800A0; // NOACTIVATE | LAYERED | TOOLWINDOW | TRANSPARENT
    const uint WindowStyle = 0x80800000; // POPUP | BORDER
    const uint ShowWithoutActivation = 0x0250; // SHOWWINDOW | NOACTIVATE | NOOWNERZORDER
    const int Margin = 12;

    static bool f8WasDown;
    static nint owner;
    static nint panel;
    static string? lastText;

    public static void Update(GameModule game, List<Player> players)
    {
        nint focused = KeyboardService.FocusedWindow();
        bool f8Down = KeyboardService.IsPhysicallyDown(KeyboardService.F8);
        bool toggle = f8Down && !f8WasDown && focused != 0;
        f8WasDown = f8Down;

        if (toggle)
        {
            if (panel != 0)
            {
                Close();
                return;
            }

            Open(focused);
        }

        if (panel == 0)
            return;

        while (PeekMessage(out Message message, panel, 0, 0, 1 /* PM_REMOVE */) != 0)
            DispatchMessage(in message);

        Point origin = new() { X = Margin, Y = Margin };
        if (focused != owner || GetClientRect(owner, out Rect client) == 0 ||
            client.Right <= Margin * 2 || client.Bottom <= Margin * 2 ||
            ClientToScreen(owner, ref origin) == 0)
        {
            ShowWindow(panel, 0); // SW_HIDE
            return;
        }

        string text = BuildText(game, players);
        if (text != lastText)
        {
            SetWindowText(panel, text);
            lastText = text;
        }

        int lines = 1 + text.Count(character => character == '\n');
        SetWindowPos(panel, 0, origin.X, origin.Y, Math.Min(540, client.Right - Margin * 2),
            Math.Min(lines * 22 + 8, client.Bottom - Margin * 2), ShowWithoutActivation);
    }

    static void Open(nint gameWindow)
    {
        owner = gameWindow;
        panel = CreateWindowEx(ExtendedStyle, "STATIC", "", WindowStyle, 0, 0, 0, 0, owner, 0, 0, 0);
        if (panel == 0 || SetLayeredWindowAttributes(panel, 0, 240, 2 /* LWA_ALPHA */) == 0)
            throw new Win32Exception(Marshal.GetLastPInvokeError());

        SendMessage(panel, 0x0030 /* WM_SETFONT */, GetStockObject(11 /* ANSI_FIXED_FONT */), 0);
    }

    public static void Close()
    {
        if (panel != 0)
            DestroyWindow(panel);
        panel = owner = 0;
        lastText = null;
    }

    static string BuildText(GameModule game, List<Player> players)
    {
        var text = new StringBuilder();
        text.AppendLine($"Nightclash debug   |   Game {game.FileVersion}   |   F8 to hide");
        text.AppendLine($"Mode: {MatchModeModule.Current}   |   Commence: {CommenceService.CurrentPhase}");

        Player? local = players.Find(player => player.IsLocalPlayer);
        if (local is null)
        {
            text.AppendLine("Local player unavailable (menu or loading)");
        }
        else
        {
            var (held, members) = GameLobbyRepository.Read(game.Base);
            text.AppendLine($"Session: {SessionRepository.GetRole(game.Base)}   |   Game lobby: {(held ? members.ToString() : "not held")}");
            text.AppendLine($"Map: 0x{local.MapId:X8}   |   {(local.IsInArena ? "Arena" : local.IsPlayerAtRoundtable ? "Roundtable" : "Expedition")}");
            text.AppendLine(FormattableString.Invariant($"World position   X {local.Position.X:F3}   Y {local.Position.Y:F3}   Z {local.Position.Z:F3}"));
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

    [StructLayout(LayoutKind.Sequential)]
    struct Point { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    struct Rect { public int Left, Top, Right, Bottom; }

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

    [LibraryImport("user32", SetLastError = true)]
    private static partial int SetLayeredWindowAttributes(nint window, uint color, byte alpha, uint flags);

    [LibraryImport("user32", EntryPoint = "SetWindowTextW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SetWindowText(nint window, string text);

    [LibraryImport("user32", EntryPoint = "SendMessageW")]
    private static partial nint SendMessage(nint window, uint message, nint wParam, nint lParam);

    [LibraryImport("user32")]
    private static partial int SetWindowPos(nint window, nint insertAfter, int x, int y, int width, int height, uint flags);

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
}
