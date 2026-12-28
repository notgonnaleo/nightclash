using Nightclash.GameApi;
using Nightclash.GameApi.UI;
using Nightclash.Shared.UI.Names;

namespace Nightclash.Mod.Services;

/// <summary>
/// Developer test of what can move on a screen of ours (console: animation_test). It can be opened anywhere a menu can.
/// </summary>
internal static class AnimationTest
{
    private static long openAtMs;
    private static int played;
    private static bool movedRight;
    private static Screen? test;

    public static void OpenAfterConsole()
    {
        const int AfterConsoleMs = 500; // as in MenuTest

        openAtMs = Environment.TickCount64 + AfterConsoleMs;
    }

    /// <summary>
    /// Main loop, every tick.
    /// </summary>
    public static void Update()
    {
        if (openAtMs != 0 && Environment.TickCount64 >= openAtMs)
        {
            openAtMs = 0;
            Open();
        }
    }

    private static void Open()
    {
        played = 0;
        movedRight = false;
        test = new Screen(AnimationTestNames.File, "ANIMATION TEST")
        {
            new Button("Play the animation", Play) { StaysOpen = true },
            new Button("Move the text", Move) { StaysOpen = true },
            new Button("Close"),
        };
        test.Label(AnimationTestNames.ByItselfTitle).Text = "1. The game plays this one, without stopping";
        test.Label(AnimationTestNames.MovedTitle).Text = "3. The mod moves this text";
        test.Label(AnimationTestNames.Moved).Text = "MOVED";
        WritePlayed(test);
        test.Open();
    }

    private static void Play()
    {
        if (test == null)
        {
            return;
        }
        played++;
        test.Animation(AnimationTestNames.Point).Play();
        WritePlayed(test);
        Log.Info($"[SCREEN] animation test: played {played} times");
    }

    private static void Move()
    {
        const int Left = 800, Right = 1500, Y = 730;

        if (test == null)
        {
            return;
        }
        movedRight = !movedRight;
        int x = movedRight ? Right : Left;
        test.Find(AnimationTestNames.Moved).MoveTo(x, Y);
        Log.Info($"[SCREEN] animation test: text moved to {x}, {Y}");
    }

    private static void WritePlayed(Screen screen)
    {
        screen.Label(AnimationTestNames.PointTitle).Text = $"2. The mod plays this one with the button: {played} times";
    }
}
