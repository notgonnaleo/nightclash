using Nightclash.Mod.Console;

namespace Nightclash.Mod.Tests;

/// <summary>
/// The developer console, without its window: what it prints goes to `printed`. `kill` is one of the cheats.
/// </summary>
public class ConsoleTests
{
    private readonly List<string> printed = [];
    private readonly List<string[]> runs = [];

    [Theory]
    [InlineData("kill")]
    [InlineData("deathmatch")]
    public void CheatDoesNotRunWithCheatsOff(string cheat)
    {
        ConsoleCommands console = GetConsole(areCheatsOn: false, cheat);

        Run(console, cheat);
        Run(console, cheat.ToUpperInvariant());

        Assert.Empty(runs);
        Assert.Contains($"{cheat} is a cheat, and sv_cheats is 0 in this version.", printed);
    }

    [Fact]
    public void CheatBehindAnAliasDoesNotRunWithCheatsOff()
    {
        ConsoleCommands console = GetConsole(areCheatsOn: false, "kill");
        console.Alias(["bye", "kill"]);

        Run(console, "bye");

        Assert.Empty(runs);
    }

    [Fact]
    public void CheatRunsWithCheatsOn()
    {
        Run(GetConsole(areCheatsOn: true, "kill"), "kill");

        Assert.Single(runs);
    }

    [Fact]
    public void QuotedArgumentKeepsItsSpaces()
    {
        Run(GetConsole(areCheatsOn: false, "say"), "say \"good game\" all");

        Assert.Equal(["good game", "all"], Assert.Single(runs));
    }

    [Fact]
    public void LineCanHoldManyCommandsAndAComment()
    {
        Run(GetConsole(areCheatsOn: false, "say"), "say one; say two // say three");

        Assert.Equal(2, runs.Count);
        Assert.Equal(["one"], runs[0]);
        Assert.Equal(["two"], runs[1]);
    }

    [Fact]
    public void AliasThatCallsItselfStops()
    {
        ConsoleCommands console = GetConsole(areCheatsOn: false, "say");
        console.Alias(["again", "say hi; again"]);

        Run(console, "again");

        Assert.Contains("Alias expansion limit reached: again", printed);
    }

    [Fact]
    public void AliasCannotTakeTheNameOfACommand()
    {
        ConsoleCommands console = GetConsole(areCheatsOn: false, "say");

        console.Alias(["say", "other"]);
        Run(console, "say hi");

        Assert.Equal(["hi"], Assert.Single(runs));
    }

    [Fact]
    public void WaitLeavesTheRestForTheNextTick()
    {
        ConsoleCommands console = GetConsole(areCheatsOn: false, "say");

        Run(console, "say one; wait; say two");
        Assert.Single(runs);

        console.Execute();
        Assert.Equal(2, runs.Count);
    }

    [Fact]
    public void VariableIsReadAndChanged()
    {
        string value = "1";
        ConsoleCommands console = GetConsole(areCheatsOn: false, "say");
        console.RegisterVariable("volume", () => value, text =>
        {
            if (!int.TryParse(text, out _))
            {
                return false;
            }
            value = text;
            return true;
        });

        Run(console, "volume");
        Run(console, "volume 5");
        Run(console, "volume loud");

        Assert.Equal("5", value);
        Assert.Equal(["volume is \"1\"", "Invalid value for volume."], printed);
    }

    [Fact]
    public void NamesAreCompletedFromTheirFirstLetters()
    {
        ConsoleCommands console = GetConsole(areCheatsOn: false, "say");
        console.RegisterVariable("sayings", () => "3", _ => true);
        console.Alias(["sayhi", "say hi"]);
        console.Alias(["other", "say other"]);

        Assert.Equal(["say", "sayhi", "sayings"], console.Complete("SA"));

        console.ListCommands("sa");
        console.ListVariables("sa");
        Assert.Equal(["say", "sayings \"3\""], printed.Select(line => line.Trim()));
    }

    [Fact]
    public void UnknownCommandIsToldToThePlayer()
    {
        Run(GetConsole(areCheatsOn: false, "say"), "sya hi");

        Assert.Equal(["Unknown command: sya"], printed);
    }

    [Fact]
    public void CommandThatFailsDoesNotStopTheNext()
    {
        ConsoleCommands console = GetConsole(areCheatsOn: false, "say");
        console.Register("broken", "", _ => throw new InvalidOperationException("no player"));

        Run(console, "broken; say hi");

        Assert.Equal(["broken: no player"], printed);
        Assert.Single(runs);
    }

    private ConsoleCommands GetConsole(bool areCheatsOn, string command)
    {
        ConsoleCommands console = new ConsoleCommands(printed.Add, areCheatsOn);
        console.Register(command, "", runs.Add);
        return console;
    }

    private static void Run(ConsoleCommands console, string line)
    {
        console.Enqueue(line);
        console.Execute();
    }
}
