using Nightclash.GameApi;
using Nightclash.GameApi.Models;
using Nightclash.GameApi.UI;

namespace Nightclash.Mod.Services;

/// <summary>
/// Opens any screen of ours with the examples it has in the editor (console: screen_show), to see it in the game before the mod uses it.
/// </summary>
internal static class ScreenPreview
{
    private static long openAtMs;
    private static string fileName = "";

    public static void OpenAfterConsole(string name)
    {
        const int AfterConsoleMs = 500; // as in MenuTest

        fileName = name;
        openAtMs = Environment.TickCount64 + AfterConsoleMs;
    }

    /// <summary>
    /// Main loop, every tick.
    /// </summary>
    public static void Update()
    {
        if (openAtMs == 0 || Environment.TickCount64 < openAtMs)
        {
            return;
        }
        openAtMs = 0;
        var screen = new Screen(fileName, fileName.ToUpperInvariant()) { new Button("Close") };
        screen.ShowSamples(Icon.HeroPortrait(Hero.Wylder));
        screen.Open();
        Log.Info($"[SCREEN] preview of \"{fileName}\"");
    }
}
