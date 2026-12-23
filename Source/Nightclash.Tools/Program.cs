using Microsoft.Extensions.Configuration;
using Nightclash.Shared.Models;
using Nightclash.Tools;
using Nightclash.Tools.GameData;
using Nightclash.Tools.Navigation;
using Nightclash.Tools.Releases;

// CLI developer tool for the C# mod.
// Nightclash.Tools gamedata [--unpacked <folder>] [--esdtool <esdtool.exe>] = builds Build/gamedata (the me3 package the C# profiles load)
// Nightclash.Tools param <ParamName> [--unpacked <folder>] = prints the rows of one param of the original regulation.bin (You can see the options of params by using Smithbox)
// Nightclash.Tools navgrid [--unpacked <folder>] = builds Source/Nightclash.Mod/Data/island.navgrid (the island's walkable cells and heights, from the game's navmeshes) and a picture in Build/navgrid
// Nightclash.Tools itemnames [--unpacked <folder>] = writes Source/Nightclash.Launcher/Assets/item-names.json (the names the launcher shows for a loadout)
// Nightclash.Tools build-release <version | --beta | --stable> [--unpacked <folder>] [--esdtool <esdtool.exe>] [--me3 <folder>] = builds the files of a release in Releases/<version> (Nightclash.zip and release.json); --beta and --stable take the next number from our server; needs the same settings as upload-beta
// Nightclash.Tools build-launcher <version | --beta | --stable> = builds the files of a launcher release in Releases/launcher/<version> (Nightclash-Launcher.exe and release.json); the same settings as build-release
// Nightclash.Tools upload-beta [version] = uploads the beta in Releases/<version> to our server, or the last one built; needs the settings Server:NightclashApiUrl, Admin:User and Admin:Password
// Nightclash.Tools upload-launcher [version] = the same for the launcher's beta in Releases/launcher/<version>

const string Usage =
    "usage: Nightclash.Tools gamedata [--unpacked <unpacked game folder>] [--esdtool <esdtool.exe>]\n" +
    "       Nightclash.Tools param <ParamName> [--unpacked <unpacked game folder>]\n" + // This reads the params inside the regulation.bin. You need a thirdparty tool to see the options probably
    "       Nightclash.Tools navgrid [--unpacked <unpacked game folder>]\n" +
    "       Nightclash.Tools itemnames [--unpacked <unpacked game folder>]\n" +
    "       Nightclash.Tools build-release <version | --beta | --stable> [--unpacked <unpacked game folder>] [--esdtool <esdtool.exe>] [--me3 <me3 folder>]\n" +
    "       Nightclash.Tools build-launcher <version | --beta | --stable>\n" +
    "       Nightclash.Tools upload-beta [version]\n" +
    "       Nightclash.Tools upload-launcher [version]";

if (args.Length == 0 || args[0] is not ("gamedata" or "param" or "navgrid" or "itemnames" or "build-release" or "build-launcher" or "upload-beta" or "upload-launcher"))
{
    Console.Error.WriteLine(Usage);
    return 2;
}

string command = args[0];
int firstOption = 1;
string? name = null; // the param's name, or the release's version
bool isNextVersion = command is "build-release" or "build-launcher" && args.Length > 1 && args[1] is ("--beta" or "--stable");
bool isUpload = command is "upload-beta" or "upload-launcher";
bool isLastBuilt = isUpload && args.Length == 1;
if (command is "param" or "build-release" or "build-launcher" || (isUpload && !isLastBuilt))
{
    if (args.Length < 2 || (args[1].StartsWith("--") && !isNextVersion))
    {
        Console.Error.WriteLine(Usage);
        return 2;
    }
    name = args[1];
    firstOption = 2;
}

string unpacked = GameDataCommand.DefaultUnpacked;
string esdTool = EsdTool.DefaultPath;
string me3 = BuildReleaseCommand.DefaultMe3Directory;
for (int i = firstOption; i < args.Length; i++)
{
    if (args[i] == "--unpacked" && i + 1 < args.Length && !isUpload && command != "build-launcher")
        unpacked = args[++i];
    else if (args[i] == "--esdtool" && i + 1 < args.Length && command is "gamedata" or "build-release")
        esdTool = args[++i];
    else if (args[i] == "--me3" && i + 1 < args.Length && command == "build-release")
        me3 = args[++i];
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
    me3 = Path.GetFullPath(me3);
    string repoRoot = RepoPaths.FindRoot(AppContext.BaseDirectory);

    IConfiguration settings = new ConfigurationBuilder().AddUserSecrets<Program>().AddEnvironmentVariables().Build();

    // SoulsFormats looks for oo2core_9_win64.dll in the current folder; the build copies it next to this program.
    Environment.CurrentDirectory = AppContext.BaseDirectory;

    if (isNextVersion)
    {
        ProductType productType = command == "build-launcher" ? ProductType.Launcher : ProductType.Mod;
        ReleaseChannel channel = name == "--beta" ? ReleaseChannel.Beta : ReleaseChannel.Stable;
        name = await NextVersion.GetNextVersion(GetServer(settings), productType, channel);
        Console.WriteLine($"next version: {name}");
    }

    if (command == "param")
        ParamCommand.Run(unpacked, name!);
    else if (command == "navgrid")
        NavGridCommand.Run(repoRoot, unpacked);
    else if (command == "itemnames")
        ItemNamesCommand.Run(repoRoot, unpacked);
    else if (command == "build-launcher")
    {
        BuildLauncherCommand.Run(repoRoot, name!, settings["Server:NightclashApiUrl"]);
    }
    else if (command == "build-release")
    {
        BuildReleaseCommand.Run(repoRoot, new BuildReleaseOptions
        {
            Version = name!,
            ApiUrl = settings["Server:NightclashApiUrl"],
            UnpackedDirectory = unpacked,
            EsdToolPath = esdTool,
            Me3Directory = me3,
        });
    }
    else if (isUpload)
    {
        ProductType productType = command == "upload-launcher" ? ProductType.Launcher : ProductType.Mod;
        await UploadBetaCommand.Run(repoRoot, productType, name, GetServer(settings));
    }
    else
        GameDataCommand.Run(repoRoot, unpacked, esdTool);
    return 0;
}
catch (Exception e)
{
    Console.Error.WriteLine($"{command} failed: {e.Message}");
    return 1;
}

static ServerClient GetServer(IConfiguration settings)
{
    return new ServerClient(settings["Server:NightclashApiUrl"], settings["Admin:User"], settings["Admin:Password"]);
}
