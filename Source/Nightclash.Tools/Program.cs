using Nightclash.Tools;
using Nightclash.Tools.GameData;

// CLI developer tool for the C# mod.
// Nightclash.Tools gamedata [--unpacked <folder>] [--esdtool <esdtool.exe>] = builds dist/csharp-gamedata (the me3 package the C# profiles load)
// Nightclash.Tools param <ParamName> [--unpacked <folder>] = prints the rows of one param of the original regulation.bin (You can see the options of params by using Smithbox)

const string Usage =
    "usage: Nightclash.Tools gamedata [--unpacked <unpacked game folder>] [--esdtool <esdtool.exe>]\n" +
    "       Nightclash.Tools param <ParamName> [--unpacked <unpacked game folder>]"; // This reads the params inside the regulation.bin. You need a thirdparty tool to see the options probably

if (args.Length == 0 || args[0] is not ("gamedata" or "param"))
{
    Console.Error.WriteLine(Usage);
    return 2;
}

string command = args[0];
int firstOption = 1;
string? paramName = null;
if (command == "param")
{
    if (args.Length < 2 || args[1].StartsWith("--"))
    {
        Console.Error.WriteLine(Usage);
        return 2;
    }
    paramName = args[1];
    firstOption = 2;
}

string unpacked = GameDataCommand.DefaultUnpacked;
string esdTool = EsdTool.DefaultPath;
for (int i = firstOption; i < args.Length; i++)
{
    if (args[i] == "--unpacked" && i + 1 < args.Length)
        unpacked = args[++i];
    else if (args[i] == "--esdtool" && i + 1 < args.Length && command == "gamedata")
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

    if (command == "param")
        ParamCommand.Run(unpacked, paramName!);
    else
        GameDataCommand.Run(repoRoot, unpacked, esdTool);
    return 0;
}
catch (Exception e)
{
    Console.Error.WriteLine($"{command} failed: {e.Message}");
    return 1;
}
