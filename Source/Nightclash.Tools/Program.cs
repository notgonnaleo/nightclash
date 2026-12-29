using Microsoft.Extensions.Configuration;
using Nightclash.Gfx.Files;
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
// Nightclash.Tools uigallery [--unpacked <folder>] = builds Build/ui-gallery/index.html, a page with the game's menu textures to pick from when making a screen (UI_GUIDE.md)
// Nightclash.Tools build mod <version | --beta | --stable> [--unpacked <folder>] [--esdtool <esdtool.exe>] [--me3 <folder>] = builds the files of a release in Releases/mod/<version> (Nightclash.zip and release.json); --beta and --stable take the next number from our server; needs the same settings as upload
// Nightclash.Tools build launcher <version | --beta | --stable> = builds the files of a launcher release in Releases/launcher/<version> (Nightclash-Launcher.exe and release.json); the same settings as build mod
// Nightclash.Tools upload mod <version | --beta | --stable> = a beta: uploads Releases/mod/<version> to our server; a stable: publishes it on GitHub as the "Latest" release and tells our server; --beta and --stable take the last one built; needs the settings Server:NightclashApiUrl, Admin:User and Admin:Password, a stable also Release:PublishKey and gh signed in
// Nightclash.Tools upload launcher <version | --beta | --stable> = a beta: the same, from Releases/launcher/<version>; a stable: publishes the exe on GitHub and tells our server; needs gh signed in

const string Usage =
    "usage: Nightclash.Tools gamedata [--unpacked <unpacked game folder>] [--esdtool <esdtool.exe>]\n" +
    "       Nightclash.Tools param <ParamName> [--unpacked <unpacked game folder>]\n" + // This reads the params inside the regulation.bin. You need a thirdparty tool to see the options probably
    "       Nightclash.Tools navgrid [--unpacked <unpacked game folder>]\n" +
    "       Nightclash.Tools itemnames [--unpacked <unpacked game folder>]\n" +
    "       Nightclash.Tools uigallery [--unpacked <unpacked game folder>]\n" +
    "       Nightclash.Tools build mod <version | --beta | --stable> [--unpacked <unpacked game folder>] [--esdtool <esdtool.exe>] [--me3 <me3 folder>]\n" +
    "       Nightclash.Tools build launcher <version | --beta | --stable>\n" +
    "       Nightclash.Tools upload mod <version | --beta | --stable>\n" +
    "       Nightclash.Tools upload launcher <version | --beta | --stable>";

if (args.Length == 0 || args[0] is not ("gamedata" or "param" or "navgrid" or "itemnames" or "uigallery" or "build" or "upload"))
{
    Console.Error.WriteLine(Usage);
    return 2;
}

string command = args[0];
int firstOption = 1;
string? name = null; // the param's name, or the release's version
ProductType productType = ProductType.Mod;
if (command == "param")
{
    if (args.Length < 2 || args[1].StartsWith("--"))
    {
        Console.Error.WriteLine(Usage);
        return 2;
    }
    name = args[1];
    firstOption = 2;
}
else if (command is "build" or "upload")
{
    if (args.Length < 3 || args[1] is not ("mod" or "launcher") || (args[2].StartsWith("--") && args[2] is not ("--beta" or "--stable")))
    {
        Console.Error.WriteLine(Usage);
        return 2;
    }
    productType = args[1] == "launcher" ? ProductType.Launcher : ProductType.Mod;
    name = args[2];
    firstOption = 3;
}
bool isModBuild = command == "build" && productType == ProductType.Mod;

string unpacked = UnpackedGame.DefaultFolder;
string esdTool = EsdTool.DefaultPath;
string me3 = BuildReleaseCommand.DefaultMe3Directory;
for (int i = firstOption; i < args.Length; i++)
{
    if (args[i] == "--unpacked" && i + 1 < args.Length && (isModBuild || command is not ("build" or "upload")))
        unpacked = args[++i];
    else if (args[i] == "--esdtool" && i + 1 < args.Length && (isModBuild || command == "gamedata"))
        esdTool = args[++i];
    else if (args[i] == "--me3" && i + 1 < args.Length && isModBuild)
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

    if (command == "build" && name is ("--beta" or "--stable"))
    {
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
    else if (command == "uigallery")
    {
        UiGalleryCommand.Run(repoRoot, unpacked);
    }
    else if (command == "build" && productType == ProductType.Launcher)
    {
        BuildLauncherCommand.Run(repoRoot, name!, settings["Server:NightclashApiUrl"]);
    }
    else if (command == "build")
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
    else if (command == "upload" && productType == ProductType.Launcher && name != "--beta"
        && (name == "--stable" || ReleaseBuild.GetChannel(name!) == ReleaseChannel.Stable))
    {
        string? version = name == "--stable" ? null : name; // null = the last stable built
        await UploadStableLauncherCommand.Run(repoRoot, version, GetServer(settings));
    }
    else if (command == "upload" && name != "--beta" && (name == "--stable" || ReleaseBuild.GetChannel(name!) == ReleaseChannel.Stable))
    {
        string? version = name == "--stable" ? null : name; // null = the last stable built
        await UploadStableModCommand.Run(repoRoot, version, GetServer(settings), settings["Release:PublishKey"]);
    }
    else if (command == "upload")
    {
        string? version = name == "--beta" ? null : name; // null = the last beta built
        await UploadBetaCommand.Run(repoRoot, productType, version, GetServer(settings));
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
