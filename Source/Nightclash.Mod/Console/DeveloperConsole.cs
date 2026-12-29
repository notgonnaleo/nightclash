using Nightclash.Mod.Services;

namespace Nightclash.Mod.Console;

/// <summary>
/// The developer console, in the style of Counter-Strike's: the window (ConsoleWindow), the command engine (ConsoleCommands:
/// `;`, alias, wait, variables) and the commands, one file per topic. A new command goes into its topic's file.
/// </summary>
internal static class DeveloperConsole
{
    internal static readonly ConsoleCommands Commands = new(ConsoleWindow.Print, ApiBuild.ModVersion.EndsWith("-dev"));

    // The game and what it looks like this tick, for the commands that read them.
    internal static GameModule? CurrentGame;
    internal static GameSnapshot CurrentSnapshot = new GameSnapshot();

    static DeveloperConsole()
    {
        BasicCommands.Register(Commands, ConsoleWindow.Print);
        ApiCommands.Register(Commands, ConsoleWindow.Print);
        GameCommands.Register(Commands, ConsoleWindow.Print);
        MatchCommands.Register(Commands, ConsoleWindow.Print);
        NetCommands.Register(Commands, ConsoleWindow.Print);
        RoomCommands.Register(Commands, ConsoleWindow.Print);
        TestCommands.Register(Commands, ConsoleWindow.Print);
        ConsoleWindow.Print("Nightclash console. Type help for commands.");
    }

    internal static nint DisplayWindow => ConsoleWindow.DisplayWindow;

    public static void Update(GameModule game, GameSnapshot snapshot)
    {
        CurrentGame = game;
        CurrentSnapshot = snapshot;
        ConsoleWindow.Update();
    }

    public static void Close() => ConsoleWindow.Close();
}
