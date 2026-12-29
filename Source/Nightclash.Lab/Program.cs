using System.Text;
using Nightclash.Lab;

// Nightclash Lab (nclab): several games with the mod on one PC, each with its own emulated Steam account. Read .claude/LAB.md.
// `nclab <command>` runs one command; `nclab` alone (the VSCode launch profile "Nightclash Lab (nclab)") opens a prompt.

const string Usage = """
    commands:
      setup [--game <dir>] [--root <dir>] [--me3 <me3.exe>] [--count <n>]
                      finds the game and me3, writes lab.local.json and makes instance folders 1..n (default 4)
      doctor          checks everything a run needs and says how to fix what is missing
      stage [n...]    makes or refreshes instance folders (default: every one already made)
      start <n> [--no-build] [--close-apps]
                      builds the mod and game data, closes Steam, sets the lab's window settings, starts instances 1..n
      add <k>         starts k more instances next to the running ones (no build)
      stop [n|all]    closes instance n, or every instance (then puts your window settings back)
      list            the running instances
      restore         puts Steam's registry key and your window settings back (games closed)
      firewall        adds a "block inbound" Windows Firewall rule per instance (asks for administrator once)
    """;

if (args.Length > 0)
    return Run(args);

// The prompt: one command per line, until exit (or the window is closed).
Console.Title = "Nightclash Lab";
Console.WriteLine($"Nightclash Lab. Type a command (help lists them, exit closes this window).\n\n{Usage}");
while (true)
{
    Console.Write("nclab> ");
    string? line = Console.ReadLine();
    if (line is null || line.Trim() is "exit" or "quit")
        return 0;
    string[] words = Split(line);
    if (words.Length > 0)
        Run(words);
    Console.WriteLine();
}

static int Run(string[] args)
{
    if (args[0] is "-h" or "--help" or "help")
    {
        Console.WriteLine(Usage);
        return 0;
    }
    try
    {
        string repoRoot = Discovery.RepoRoot(AppContext.BaseDirectory);
        LabConfig? config = LabConfig.Load(repoRoot);
        string command = args[0];
        string[] rest = args[1..];

        if (command == "setup")
            return Commands.Setup(repoRoot, config, rest);
        if (command == "doctor")
            return Doctor.Run(config, repoRoot);

        if (config is null && command is "start" or "add" or "stage" or "firewall")
        {
            // First use on this PC: set it up with everything found on its own, then go on.
            Console.WriteLine($"No {LabConfig.FileName} yet: running nclab setup first.");
            Commands.Setup(repoRoot, null, []);
            config = LabConfig.Load(repoRoot);
        }
        if (config is null)
        {
            Console.Error.WriteLine($"No {LabConfig.FileName} yet: run `nclab setup` first.");
            return 1;
        }
        Commands.RecoverSteamKey(config);
        return command switch
        {
            "stage" => Commands.Stage(repoRoot, config, rest),
            "start" => Commands.Start(repoRoot, config, rest),
            "add" => Commands.Add(repoRoot, config, rest),
            "stop" => Commands.Stop(config, rest),
            "list" => Commands.List(config),
            "restore" => Commands.Restore(config),
            "firewall" => Commands.Firewall(config),
            _ => Fail($"unknown command '{command}'\n\n{Usage}"),
        };
    }
    catch (Exception error) when (error is InvalidOperationException or IOException or UnauthorizedAccessException or ArgumentException or FormatException)
    {
        Console.Error.WriteLine($"nclab: {error.Message}");
        return 1;
    }
}

static int Fail(string message)
{
    Console.Error.WriteLine(message);
    return 2;
}

// Words of a typed line; "double quotes" keep spaces (a path).
static string[] Split(string line)
{
    var words = new List<string>();
    var word = new StringBuilder();
    bool quoted = false, any = false;
    foreach (char c in line)
    {
        if (c == '"')
        {
            quoted = !quoted;
            any = true;
        }
        else if (char.IsWhiteSpace(c) && !quoted)
        {
            if (any)
                words.Add(word.ToString());
            word.Clear();
            any = false;
        }
        else
        {
            word.Append(c);
            any = true;
        }
    }
    if (any)
        words.Add(word.ToString());
    return [.. words];
}
