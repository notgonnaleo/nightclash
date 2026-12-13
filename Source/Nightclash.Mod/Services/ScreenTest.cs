using Nightclash.GameApi.UI;
using Nightclash.Shared;

namespace Nightclash.Mod.Services;

/// <summary>
/// Developer test of the mod's own screens (console: screen_test): a match room with made-up players. Nothing is sent to anyone.
/// It shows our layout file, texts that change while the screen is open, parts that hide, and rows on the same screen.
/// </summary>
internal static class ScreenTest
{
    const int AfterConsoleMs = 500; // as in MenuTest
    const int JoinEveryMs = 2_000;

    static readonly string[] Rivals = ["Wylder", "João & Zoë", "<Recluse>"];

    static long openAtMs, openedMs;
    static bool inTeamB, teamBHidden;
    static Screen? room;

    public static void OpenAfterConsole() => openAtMs = Environment.TickCount64 + AfterConsoleMs;

    /// <summary>
    /// Main loop, every tick.
    /// </summary>
    public static void Update()
    {
        long now = Environment.TickCount64;
        if (openAtMs != 0 && now >= openAtMs)
        {
            openAtMs = 0;
            openedMs = now;
            Open();
        }
        if (room is { IsOpen: true })
            Write(room);
    }

    static void Open()
    {
        room = new Screen(ScreenLayouts.Room, "CUSTOM MATCH")
        {
            new Button("Change team", () => { inTeamB = !inTeamB; Open(); }),
            new Button(teamBHidden ? "Show team B" : "Hide team B", () => { teamBHidden = !teamBHidden; Open(); }),
            new Button("Open a menu and come back", OpenMenu),
            new Button("Close"),
        };
        Write(room);
        room.Open();
    }

    static void OpenMenu()
    {
        var menu = new Menu("INVITE FRIENDS") { Cancelled = Open };
        menu.Add(new Button("Back to the room", Open));
        menu.Open();
    }

    static void Write(Screen screen)
    {
        long open = Environment.TickCount64 - openedMs;
        int joined = (int)(open / JoinEveryMs) % (Rivals.Length + 1); // one more every two seconds, then empty again
        string[] teamA = inTeamB ? ["Guardian"] : ["You", "Guardian"];
        string[] teamB = [.. inTeamB ? new[] { "You" } : [], .. Rivals.Take(joined)];

        screen.Label("TeamATitle").Text = $"TEAM A  {teamA.Length}/3";
        screen.Label("TeamAPlayers").Text = string.Join('\n', teamA);
        screen.Label("TeamBTitle").Text = $"TEAM B  {teamB.Length}/4";
        screen.Label("TeamBPlayers").Text = string.Join('\n', teamB);
        screen.Label("Info").Text = $"Arena  ·  best of 5  ·  open for {open / 1000} s";
        foreach (string part in new[] { "TeamBBox", "TeamBTitle", "TeamBPlayers" })
            screen.Find(part).Visible = !teamBHidden;
    }
}
