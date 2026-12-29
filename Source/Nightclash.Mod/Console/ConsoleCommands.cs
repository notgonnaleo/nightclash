using System.Text;

namespace Nightclash.Mod.Console;

internal sealed class ConsoleCommands(Action<string> print, bool areCheatsOn)
{
    const int MaxCommands = 256;

    // The commands and variables that change a match, or that only we need. They run with sv_cheats 1.
    static readonly HashSet<string> CheatNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "kill", "deathmatch", "changeteam", "clock", "net_test", "menu_test", "screen_test", "animation_test", "scoreboard_test", "screen_show", "mm_need", "br_enemy_hp", "br_hawk_secs", "br_day1_secs",
        "br_day2_secs", "br_dm_hold_secs", "br_dm_close_secs",
    };

    readonly Dictionary<string, (string Help, Action<string[]> Run)> commands = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, (Func<string> Read, Func<string, bool> Write)> variables = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, string> aliases = new(StringComparer.OrdinalIgnoreCase);
    readonly LinkedList<(string[] Args, int Depth)> pending = new();

    /// <summary>
    /// The sv_cheats variable: 1 in our own builds, 0 in a release, and nobody can change it.
    /// </summary>
    public bool AreCheatsOn => areCheatsOn;

    public void Register(string name, string help, Action<string[]> run) => commands.Add(name, (help, run));
    public void RegisterVariable(string name, Func<string> read, Func<string, bool> write) => variables.Add(name, (read, write));

    public string[] Complete(string prefix) => commands.Keys.Concat(variables.Keys).Concat(aliases.Keys)
        .Where(name => name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).Order(StringComparer.OrdinalIgnoreCase).ToArray();

    public void ListCommands(string prefix)
    {
        foreach (string name in Complete(prefix).Where(commands.ContainsKey))
            print($"{name,-16} {commands[name].Help}");
    }

    public void ListVariables(string prefix)
    {
        foreach (string name in Complete(prefix).Where(variables.ContainsKey))
            print($"{name} \"{variables[name].Read()}\"");
    }

    public void Alias(string[] args)
    {
        if (args.Length == 0)
        {
            foreach (var (name, value) in aliases.OrderBy(pair => pair.Key))
                print($"{name} \"{value}\"");
            return;
        }

        string nameToSet = args[0];
        if (nameToSet.Length == 0 || !nameToSet.All(c => char.IsAsciiLetterOrDigit(c) || c == '_') ||
            commands.ContainsKey(nameToSet) || variables.ContainsKey(nameToSet))
        {
            print("Alias names use letters, digits, and underscores and cannot shadow commands or cvars.");
            return;
        }

        if (args.Length == 1)
            print(aliases.TryGetValue(nameToSet, out string? existing) ? existing : $"Unknown alias: {nameToSet}");
        else
            aliases[nameToSet] = string.Join(' ', args.Skip(1));
    }

    public void Enqueue(string line)
    {
        foreach (string[] args in Parse(line))
        {
            if (pending.Count >= MaxCommands)
            {
                print("Command buffer is full.");
                break;
            }
            pending.AddLast((args, 0));
        }
    }

    public void Execute()
    {
        for (int count = 0; count < MaxCommands && pending.First is { } next; count++)
        {
            var (args, depth) = next.Value;
            pending.RemoveFirst();
            string name = args[0];
            if (name.Equals("wait", StringComparison.OrdinalIgnoreCase))
                return;
            if (!areCheatsOn && CheatNames.Contains(name))
            {
                print($"{name} is a cheat, and sv_cheats is 0 in this version.");
                continue;
            }
            if (commands.TryGetValue(name, out var command))
            {
                try
                {
                    command.Run(args[1..]);
                }
                catch (InvalidOperationException error)
                {
                    print($"{name}: {error.Message}");
                }
            }
            else if (variables.TryGetValue(name, out var variable))
            {
                if (args.Length == 1)
                    print($"{name} is \"{variable.Read()}\"");
                else if (args.Length != 2 || !variable.Write(args[1]))
                    print($"Invalid value for {name}.");
            }
            else if (aliases.TryGetValue(name, out string? alias))
            {
                var expansion = Parse(alias);
                if (depth >= 16 || expansion.Count + pending.Count > MaxCommands)
                    print($"Alias expansion limit reached: {name}");
                else
                    foreach (string[] expanded in expansion.AsEnumerable().Reverse())
                        pending.AddFirst((expanded, depth + 1));
            }
            else
                print($"Unknown command: {name}");
        }
    }

    static List<string[]> Parse(string line)
    {
        var result = new List<string[]>();
        var args = new List<string>();
        var token = new StringBuilder();
        bool quoted = false, started = false;

        void EndToken()
        {
            if (!started)
                return;
            args.Add(token.ToString());
            token.Clear();
            started = false;
        }

        void EndCommand()
        {
            EndToken();
            if (args.Count == 0)
                return;
            result.Add(args.ToArray());
            args.Clear();
        }

        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (quoted && c == '\\' && i + 1 < line.Length && line[i + 1] is '"' or '\\')
                token.Append(line[++i]);
            else if (c == '"')
            {
                quoted = !quoted;
                started = true;
            }
            else if (!quoted && c == '/' && !started && i + 1 < line.Length && line[i + 1] == '/')
            {
                while (i + 1 < line.Length && line[i + 1] is not ('\r' or '\n'))
                    i++;
            }
            else if (!quoted && c is ';' or '\r' or '\n')
                EndCommand();
            else if (!quoted && char.IsWhiteSpace(c))
                EndToken();
            else
            {
                token.Append(c);
                started = true;
            }
        }
        EndCommand();
        return result;
    }
}
