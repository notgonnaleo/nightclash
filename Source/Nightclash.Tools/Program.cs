using Nightclash.Tools;
using Nightclash.Tools.GameData;

// Developer tools for the C# mod.
// Nightclash.Tools gamedata [--unpacked <folder>] = builds dist/csharp-gamedata (the me3 package the C# profiles load)

const string Usage = "usage: Nightclash.Tools gamedata [--unpacked <unpacked game folder>]";

if (args.Length == 0 || args[0] != "gamedata")
{
    Console.Error.WriteLine(Usage);
    return 2;
}

string unpacked = GameDataCommand.DefaultUnpacked;
for (int i = 1; i < args.Length; i++)
{
    if (args[i] == "--unpacked" && i + 1 < args.Length)
        unpacked = args[++i];
    else
    {
        Console.Error.WriteLine(Usage);
        return 2;
    }
}

try
{
    // Resolve every path before the current folder changes below.
    unpacked = Path.GetFullPath(unpacked);
    string repoRoot = RepoPaths.FindRoot(AppContext.BaseDirectory);

    // SoulsFormats looks for oo2core_9_win64.dll in the current folder; the build copies it next to this program.
    Environment.CurrentDirectory = AppContext.BaseDirectory;

    GameDataCommand.Run(repoRoot, unpacked);
    return 0;
}
catch (Exception e)
{
    Console.Error.WriteLine($"gamedata failed: {e.Message}");
    return 1;
}
