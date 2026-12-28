using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Nightclash.Launcher.Repositories;

/// <summary>
/// The game's folder on this PC, with Seamless Co-op and Nightclash inside it.
/// </summary>
public static class GameFilesRepository
{
    /// <summary>
    /// The mod's folder inside the game's.
    /// </summary>
    private const string ModDirectoryName = "Nightclash";

    /// <summary>
    /// The mod's folder in the releases up to v0.4.x.
    /// </summary>
    private const string OldModDirectoryName = "NightreignPvP";

    /// <summary>
    /// The folder that holds nightreign.exe: the one the player chose, else the one in a Steam library. Null when there is none.
    /// </summary>
    public static string? GetGameDirectory()
    {
        string? chosenDirectory = LauncherSettingsRepository.GetSettings().GameDirectory;
        if (chosenDirectory != null && IsGameDirectory(chosenDirectory))
        {
            return chosenDirectory;
        }
        return GetSteamGameDirectory();
    }

    /// <summary>
    /// True when the folder holds the game itself.
    /// </summary>
    public static bool IsGameDirectory(string directory)
    {
        return File.Exists(Path.Combine(directory, "nightreign.exe"));
    }

    private static string? GetSteamGameDirectory()
    {
        const string GameSubfolder = @"steamapps\common\ELDEN RING NIGHTREIGN\Game";

        foreach (string library in GetSteamLibraries())
        {
            string directory = Path.GetFullPath(Path.Combine(library, GameSubfolder));
            if (IsGameDirectory(directory))
            {
                return directory;
            }
        }
        return null;
    }

    /// <summary>
    /// True when Seamless Co-op is in the game's folder.
    /// </summary>
    public static bool IsSeamlessCoopInstalled(string gameDirectory)
    {
        return File.Exists(GetSeamlessCoopDll(gameDirectory));
    }

    /// <summary>
    /// The SHA-256 of the installed nrsc.dll in hex, which tells its version. Null when it cannot be read.
    /// </summary>
    public static string? GetSeamlessCoopHash(string gameDirectory)
    {
        try
        {
            using FileStream dll = File.OpenRead(GetSeamlessCoopDll(gameDirectory));
            return Convert.ToHexString(SHA256.HashData(dll));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// True when Nightclash has its folder inside the game's, complete or not.
    /// </summary>
    public static bool IsModInstalled(string gameDirectory)
    {
        return Directory.Exists(GetModDirectory(gameDirectory));
    }

    /// <summary>
    /// The files Nightclash cannot start without that are not on disk.
    /// </summary>
    public static List<string> GetMissingModFiles(string gameDirectory)
    {
        return GetMissingFiles(GetModDirectory(gameDirectory));
    }

    private static List<string> GetMissingFiles(string modDirectory)
    {
        string[] neededFiles =
        [
            GetModDllName(modDirectory),
            @"me3\me3.exe",
            @"gamedata\regulation.bin",
            @"gamedata\event\m10_00_00_00.emevd.dcx",
            @"gamedata\map\mapstudio\m60_00_00_99.msb.dcx",
        ];

        return neededFiles.Where(file => !File.Exists(Path.Combine(modDirectory, file))).ToList();
    }

    /// <summary>
    /// The version of the installed mod, or null when its dll is not there.
    /// </summary>
    public static string? GetModVersion(string gameDirectory)
    {
        string dll = GetModDll(gameDirectory);
        if (!File.Exists(dll))
        {
            return null;
        }
        if (IsOldMod(gameDirectory))
        {
            return GetOldModVersion(gameDirectory);
        }
        // The build adds "+" and the commit to the version.
        return FileVersionInfo.GetVersionInfo(dll).ProductVersion?.Split('+')[0];
    }

    /// <summary>
    /// The mod's dll, installed or not.
    /// </summary>
    public static string GetModDll(string gameDirectory)
    {
        string modDirectory = GetModDirectory(gameDirectory);
        return Path.Combine(modDirectory, GetModDllName(modDirectory));
    }

    /// <summary>
    /// True when the installed mod is a release up to v0.4.x.
    /// </summary>
    public static bool IsOldMod(string gameDirectory)
    {
        return IsOldModDirectory(GetModDirectory(gameDirectory));
    }

    /// <summary>
    /// True when the folder is the one of a release up to v0.4.x.
    /// </summary>
    public static bool IsOldModDirectory(string modDirectory)
    {
        return Path.GetFileName(modDirectory) == OldModDirectoryName;
    }

    private static string GetModDllName(string modDirectory)
    {
        return IsOldModDirectory(modDirectory) ? "nrpvp.dll" : "Nightclash.Mod.dll";
    }

    /// <summary>
    /// The log of the last time the mod ran, or null when there is none.
    /// </summary>
    public static string? GetNewestLog(string gameDirectory)
    {
        return GetLogs(gameDirectory).MaxBy(file => file.LastWriteTimeUtc)?.FullName;
    }

    /// <summary>
    /// Every log on this PC. The mod writes one next to its dll at every start.
    /// </summary>
    public static List<FileInfo> GetLogs(string gameDirectory)
    {
        DirectoryInfo modDirectory = new(GetModDirectory(gameDirectory));
        return modDirectory.Exists ? modDirectory.EnumerateFiles("nightclash-*.log").ToList() : [];
    }

    /// <summary>
    /// A zip with this log inside.
    /// </summary>
    public static byte[] GetZippedLog(string logPath)
    {
        using MemoryStream zipped = new();
        using (ZipArchive zip = new(zipped, ZipArchiveMode.Create))
        {
            zip.CreateEntryFromFile(logPath, Path.GetFileName(logPath));
        }
        return zipped.ToArray();
    }

    /// <summary>
    /// True while the game is open.
    /// </summary>
    public static bool IsGameRunning()
    {
        return Process.GetProcessesByName("nightreign").Length > 0;
    }

    /// <summary>
    /// Nightclash's folder inside the game's. A release up to v0.4.x has its own, so both can be there: the one with all its files is
    /// used, the new one first.
    /// </summary>
    public static string GetModDirectory(string gameDirectory)
    {
        string modDirectory = Path.Combine(gameDirectory, ModDirectoryName);
        string oldModDirectory = Path.Combine(gameDirectory, OldModDirectoryName);
        if (GetMissingFiles(modDirectory).Count == 0)
        {
            return modDirectory;
        }
        if (GetMissingFiles(oldModDirectory).Count == 0)
        {
            return oldModDirectory;
        }
        return Directory.Exists(oldModDirectory) && !Directory.Exists(modDirectory) ? oldModDirectory : modDirectory;
    }

    /// <summary>
    /// Seamless Co-op's dll, installed or not.
    /// </summary>
    public static string GetSeamlessCoopDll(string gameDirectory)
    {
        return Path.Combine(gameDirectory, "SeamlessCoop", "nrsc.dll");
    }

    /// <summary>
    /// The releases up to v0.4.x say their version in the first line of VERSION.txt ("version 0.4.7"), not in the dll.
    /// The first ones and our test zips have no number there: they count as 0.0.0, older than every release.
    /// </summary>
    private static string? GetOldModVersion(string gameDirectory)
    {
        const string UnknownVersion = "0.0.0";

        try
        {
            string? firstLine = File.ReadLines(Path.Combine(GetModDirectory(gameDirectory), "VERSION.txt")).FirstOrDefault();
            string? version = firstLine?.Replace("version ", "").Trim();
            return Version.TryParse(version, out _) ? version : UnknownVersion;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Steam's own folder, then the libraries the player added on other drives.
    /// </summary>
    private static List<string> GetSteamLibraries()
    {
        const string LibraryPathPattern = "\"path\"\\s+\"([^\"]+)\"";

        string? steamDirectory = SteamRepository.GetSteamDirectory();
        if (steamDirectory == null)
        {
            return [];
        }

        List<string> libraries = [steamDirectory];
        string librariesFile = Path.Combine(steamDirectory, "steamapps", "libraryfolders.vdf");
        try
        {
            foreach (Match match in Regex.Matches(File.ReadAllText(librariesFile), LibraryPathPattern))
            {
                libraries.Add(match.Groups[1].Value.Replace(@"\\", @"\"));
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Steam's list cannot be read: its own folder is still worth a look.
        }
        return libraries;
    }
}
