using Nightclash.GameApi.UI;

namespace Nightclash.Mod.Services;

/// <summary>
/// Developer test of the mod's own menus (console: menu_test): choosing, backing out, submenus, a long list, texts that change
/// and closing from code. It changes nothing in the game or the match.
/// </summary>
internal static class MenuTest
{
    const int CloseAfterMs = 3_000;

    /// <summary>
    /// The console's Enter key must be up before the menu is there, or it could press the first row.
    /// </summary>
    const int AfterConsoleMs = 500;

    static long openAtMs;
    static int timesOpened;
    static Menu? closing;
    static long closeAtMs;

    public static void OpenAfterConsole() => openAtMs = Environment.TickCount64 + AfterConsoleMs;

    static void Open()
    {
        timesOpened++;
        new Menu("CUSTOM MATCH")
        {
            new Button("Create room", () => Say("Create room")),
            new Button("Join room", () => Say("Join room")),
            new Button("Invite friends", OpenFriends),
            new Button($"Opened {timesOpened} times (open again)", Open),
            new Button($"Close by itself in {CloseAfterMs / 1000} seconds", OpenAndClose),
        }.Open();
    }

    /// <summary>
    /// Main loop, every tick.
    /// </summary>
    public static void Update()
    {
        long now = Environment.TickCount64;
        if (openAtMs != 0 && now >= openAtMs)
        {
            openAtMs = 0;
            Open();
        }
        if (closing is null || now < closeAtMs)
            return;
        bool wasOpen = closing.IsOpen;
        closing.Close();
        closing = null;
        Say(wasOpen ? "Closed from code" : "It was closed before the time");
    }

    static void OpenFriends()
    {
        var friends = new Menu("INVITE FRIENDS") { Cancelled = Open }; // backing out goes to the first menu
        for (int number = 1; number <= Menu.MaxRows; number++)
        {
            string name = number == 2 ? "<João & Zoë>" : $"Friend {number}";
            friends.Add(new Button(name, () => Say($"Invited {name}")));
        }
        friends.Open();
    }

    static void OpenAndClose()
    {
        closing = new Menu("WAIT") { new Button("Do not press anything"), new Button("Really"), new Button("Just wait") };
        closeAtMs = Environment.TickCount64 + CloseAfterMs;
        closing.Open();
    }

    static void Say(string line) => ToastRepository.ShowToast($"[menu_test] {line}");
}
