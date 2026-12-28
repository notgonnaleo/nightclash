using Nightclash.GameApi.Repositories;
using Nightclash.Mod.Modules;
using Nightclash.Mod.Services;

namespace Nightclash.Mod.Console;

/// <summary>
/// The console commands that open test screens in the game's own window.
/// </summary>
internal static class TestCommands
{
    public static void Register(ConsoleCommands commands, Action<string> print)
    {
        commands.Register("menu_test", "Open a test menu in the game's own window (closes the console)", _ =>
        {
            ConsoleWindow.Close(); // the game only reads the keyboard while its window has the focus
            MenuTest.OpenAfterConsole();
        });
        commands.Register("screen_test", "Open a made-up match room with the mod's own layout (closes the console)", _ =>
        {
            ConsoleWindow.Close();
            ScreenTest.OpenAfterConsole();
        });
        commands.Register("animation_test", "Open a screen with two animations and a text that moves (closes the console)", _ =>
        {
            ConsoleWindow.Close();
            AnimationTest.OpenAfterConsole();
        });
        commands.Register("scoreboard_test", "Open a made-up end of match at the Roundtable: scoreboard_test [solo|duo|trio|arena] (closes the console)", args =>
        {
            ConsoleWindow.Close();
            ScoreboardMenu.Show(ScoreboardTest.GetResult(args.Length > 0 ? args[0] : ""));
        });
        commands.Register("screen_show", "Open a screen made in the UI editor, with its examples: screen_show [name] (closes the console)", args =>
        {
            string[] names = ScreenFileRepository.GetScreenNames();
            if (args.Length == 0 || !names.Contains(args[0]))
            {
                print($"screen_show [{string.Join("|", names)}]");
                return;
            }
            ConsoleWindow.Close();
            ScreenPreview.OpenAfterConsole(args[0]);
        });
    }
}
