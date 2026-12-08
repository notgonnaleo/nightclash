using Nightclash.Tools;
using Nightclash.Tools.GameData;

// CLI developer tool for the C# mod.
// Nightclash.Tools gamedata [--unpacked <folder>] [--esdtool <esdtool.exe>] = builds dist/csharp-gamedata (the me3 package the C# profiles load)

const string Usage = "usage: Nightclash.Tools gamedata [--unpacked <unpacked game folder>] [--esdtool <esdtool.exe>]";

if (args.Length == 0 || args[0] != "gamedata")
{
    Console.Error.WriteLine(Usage);
    return 2;
}

string unpacked = GameDataCommand.DefaultUnpacked;
string esdTool = EsdTool.DefaultPath;
for (int i = 1; i < args.Length; i++)
{
    if (args[i] == "--unpacked" && i + 1 < args.Length)
        unpacked = args[++i];
    else if (args[i] == "--esdtool" && i + 1 < args.Length)
        esdTool = args[++i];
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
    esdTool = Path.GetFullPath(esdTool);
    string repoRoot = RepoPaths.FindRoot(AppContext.BaseDirectory);

    // SoulsFormats looks for oo2core_9_win64.dll in the current folder; the build copies it next to this program.
    Environment.CurrentDirectory = AppContext.BaseDirectory;

    GameDataCommand.Run(repoRoot, unpacked, esdTool);
    return 0;
}
catch (Exception e)
{
    Console.Error.WriteLine($"gamedata failed: {e.Message}");
    return 1;
}
