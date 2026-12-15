using Nightclash.GameApi.UI;
using Nightclash.Shared;

namespace Nightclash.Mod.Services;

/// <summary>
/// Developer test of the mod's own screens (console: screen_test): a match room with made-up players. Nothing is sent to anyone.
/// Almost everything happens without closing the screen: rows and texts that change, a typed name, and the heroes' portraits.
/// </summary>
internal static class ScreenTest
{
    const int AfterConsoleMs = 500; // as in MenuTest
    const int JoinEveryMs = 2_000;

    static readonly string[] Rivals = ["Wylder", "João & Zoë", "<Recluse>"];
    static readonly string[] Heroes = ["Wylder", "Guardian", "Ironeye", "Duchess", "Raider", "Revenant", "Recluse", "Executor"];

    static long openAtMs, openedMs;
    static bool ready, inTeamB;
    static int hero;
    static string roomName = "Arena";
    static Screen? room;

    static readonly Button Ready = new("", () => ready = !ready) { StaysOpen = true };
    static readonly Button Team = new("", () => inTeamB = !inTeamB) { StaysOpen = true };
    static readonly Button Hero = new("", () => hero = (hero + 1) % Heroes.Length) { StaysOpen = true };
    static readonly Button Name = new("", () => room?.AskText("Info", roomName, typed => roomName = typed)) { StaysOpen = true };
    static readonly Button Close = new("");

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
        room = new Screen(ScreenLayouts.Room, "CUSTOM MATCH") { Ready, Team, Hero, Name, new Button("Open a menu and come back", OpenMenu), Close };
        Modules.CustomRoomMenu.ShowBoxes(room, ScreenLayouts.RoomTwoTeams);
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

        Ready.Text = ready ? "Ready: YES" : "Ready: no";
        Team.Text = inTeamB ? "Team: B" : "Team: A";
        Hero.Text = $"Hero: {Heroes[hero]}";
        Name.Text = $"Room name: {roomName}";
        Close.Text = $"Close (open for {open / 1000} s)";

        screen.Label("TeamATitle").Text = $"TEAM A  {teamA.Length}/3";
        screen.Label("TeamAPlayers").Text = string.Join('\n', teamA);
        screen.Label("TeamBTitle").Text = $"TEAM B  {teamB.Length}/4";
        screen.Label("TeamBPlayers").Text = string.Join('\n', teamB);
        screen.Label("Info").Text = $"{roomName}  ·  best of 5";
        screen.Picture("TeamAHero").Icon = inTeamB ? null : Icon.HeroPortrait(hero + 1);
        screen.Picture("TeamBHero").Icon = inTeamB ? Icon.HeroEmblem(hero + 1) : null;
    }
}
