using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Nightclash.Lab;

/// <summary>
/// Finds what setup needs on this PC: the repository, the game's folder (through Steam's library list) and me3.
/// </summary>
public static partial class Discovery
{
    const string GameSubfolder = @"steamapps\common\ELDEN RING NIGHTREIGN\Game";

    /// <summary>The repository root: the first folder, going up from `start`, that holds .git.</summary>
    public static string RepoRoot(string start)
    {
        for (DirectoryInfo? dir = new(start); dir is not null; dir = dir.Parent)
        {
            string git = Path.Combine(dir.FullName, ".git");
            if (Directory.Exists(git) || File.Exists(git))
                return dir.FullName;
        }
        throw new DirectoryNotFoundException($"no repository root (.git) above {start}");
    }

    /// <summary>This project's folder: it holds the emulator (gbe_fork\) and this PC's lab.local.json.</summary>
    public static string ProjectDir(string repoRoot) => Path.Combine(repoRoot, "Source", "Nightclash.Lab");

    /// <summary>The game's folder in any Steam library on this PC, or null.</summary>
    public static string? FindGameDir()
    {
        string? steam = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
        if (steam is null)
            return null;
        var libraries = new List<string> { steam };
        string vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
        if (File.Exists(vdf))
            foreach (Match match in LibraryPath().Matches(File.ReadAllText(vdf)))
                libraries.Add(match.Groups[1].Value.Replace(@"\\", @"\"));
        foreach (string library in libraries)
        {
            string game = Path.GetFullPath(Path.Combine(library, GameSubfolder));
            if (File.Exists(Path.Combine(game, "nightreign.exe")))
                return game;
        }
        return null;
    }

    /// <summary>me3.exe on PATH or in its installer's folder, or null.</summary>
    public static string? FindMe3()
    {
        foreach (string dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            string candidate = Path.Combine(dir.Trim(), "me3.exe");
            if (File.Exists(candidate))
                return candidate;
        }
        string installed = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "me3", "bin", "me3.exe");
        return File.Exists(installed) ? installed : null;
    }

    /// <summary>The default lab folder: NightclashLab at the root of the game's drive (hard links need the same drive).</summary>
    public static string DefaultRoot(string gameDir) => Path.Combine(Path.GetPathRoot(gameDir)!, "NightclashLab");

    [GeneratedRegex("\"path\"\\s+\"([^\"]+)\"")]
    private static partial Regex LibraryPath();
}
