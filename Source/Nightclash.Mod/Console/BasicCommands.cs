using Nightclash.Mod.Services;

namespace Nightclash.Mod.Console;

/// <summary>
/// The console's own commands: help, lists, alias, wait, echo, clear, logs and the con_ variables.
/// </summary>
internal static class BasicCommands
{
    public static void Register(ConsoleCommands commands, Action<string> print)
    {
        commands.Register("help", "List commands and controls", args =>
        {
            string prefix = args.FirstOrDefault() ?? "";
            print("COMMANDS");
            commands.ListCommands(prefix);
            print("\nVARIABLES");
            commands.ListVariables(prefix);
            print("\nKEYBOARD\nGrave / F8   Toggle     Esc   Close     Enter      Run\nUp / Down    History    Tab   Complete  PgUp/PgDn  Scroll");
        });
        commands.Register("cmdlist", "List commands matching an optional prefix", args => commands.ListCommands(args.FirstOrDefault() ?? ""));
        commands.Register("cvarlist", "List variables matching an optional prefix", args => commands.ListVariables(args.FirstOrDefault() ?? ""));
        commands.Register("alias", "List aliases or define alias name \"command; command\"", commands.Alias);
        commands.Register("wait", "Resume the command buffer on the next console update", _ => { });
        commands.Register("echo", "Print text", args => print(string.Join(' ', args)));
        commands.Register("clear", "Clear console output", _ => ConsoleWindow.Clear());
        commands.Register("hideconsole", "Return keyboard focus to the game", _ => ConsoleWindow.Close());
        commands.Register("logs", "Print recent Nightclash log messages", _ =>
        {
            foreach (string line in Log.Recent())
            {
                print(line);
            }
        });

        commands.RegisterVariable("sv_cheats", () => commands.AreCheatsOn ? "1" : "0", _ =>
        {
            print("sv_cheats cannot be changed in this version.");
            return true;
        });
        commands.RegisterVariable("con_history", () => ConsoleWindow.MaxHistory.ToString(), _ => false);
        commands.RegisterVariable("con_lines", () => ConsoleWindow.MaxLines.ToString(), _ => false);
        commands.RegisterVariable("con_echo", () => ConsoleWindow.Echo ? "1" : "0", value =>
        {
            if (value != "0" && value != "1")
            {
                return false;
            }
            ConsoleWindow.Echo = value == "1";
            return true;
        });
    }
}
