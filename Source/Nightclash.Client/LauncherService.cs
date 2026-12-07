using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Nightclash;

internal static class LauncherService
{
    private const string GameName = "ELDEN RING NIGHTREIGN";
    private static readonly string[] ForeignFiles = ["winmm.dll", "dlllist.txt", "OnlineFix.ini", "OnlineFix64.dll", "OnlineFix.url", "steam_emu.ini", "ColdClientLoader.ini", "steam_settings"];
    private static readonly string[] RequiredFiles =
    [
        "nightreign.exe", "SeamlessCoop/nrsc.dll", "NightreignPvP/nrpvp.dll",
        "NightreignPvP/me3/me3.exe", "NightreignPvP/gamedata/event/m10_00_00_00.emevd.dcx",
        "NightreignPvP/gamedata/map/mapstudio/m60_00_00_99.msb.dcx"
    ];

    public static string? NormalizeGameFolder(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        if (File.Exists(Path.Combine(path, "nightreign.exe"))) return path;
        string nested = Path.Combine(path, "Game");
        return File.Exists(Path.Combine(nested, "nightreign.exe")) ? nested : null;
    }

    public static string? DetectGameFolder()
    {
        var roots = new List<string>();
        if (OperatingSystem.IsWindows())
        {
            using var current = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            using var machine = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Valve\Steam");
            if (current?.GetValue("SteamPath") is string path) roots.Add(path);
            if (machine?.GetValue("InstallPath") is string install) roots.Add(install);
        }
        else
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            roots.Add(Path.Combine(home, ".steam", "steam"));
            roots.Add(Path.Combine(home, ".local", "share", "Steam"));
            roots.Add(Path.Combine(home, "Library", "Application Support", "Steam"));
        }
        foreach (string root in roots.Distinct())
        {
            var libraries = new List<string> { root };
            string vdf = Path.Combine(root, "steamapps", "libraryfolders.vdf");
            try
            {
                if (File.Exists(vdf))
                    foreach (Match match in Regex.Matches(File.ReadAllText(vdf), "\\\"path\\\"\\s+\\\"((?:\\\\\\\\|[^\\\"])*)\\\""))
                        libraries.Add(match.Groups[1].Value.Replace("\\\\", "\\"));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            foreach (string library in libraries)
            {
                string? game = NormalizeGameFolder(Path.Combine(library, "steamapps", "common", GameName));
                if (game is not null) return game;
            }
        }
        return null;
    }

    public static IReadOnlyList<string> MissingFiles(string? game)
    {
        if (game is null) return ["Game folder not found"];
        return RequiredFiles.Where(file => !File.Exists(Path.Combine(game, file.Replace('/', Path.DirectorySeparatorChar)))).ToArray();
    }

    public static IReadOnlyList<string> FindForeignFiles(string? game)
    {
        if (game is null || !Directory.Exists(game)) return [];
        try
        {
            return Directory.EnumerateFileSystemEntries(game).Select(Path.GetFileName)
                .Where(name => name is not null && ForeignFiles.Contains(name, StringComparer.OrdinalIgnoreCase))
                .Select(name => name!).OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToArray();
        }
        catch (IOException) { return []; }
        catch (UnauthorizedAccessException) { return []; }
    }

    public static async Task<string?> FileHashAsync(string path)
    {
        try
        {
            await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 131072, true);
            return Convert.ToHexString(await SHA256.HashDataAsync(file));
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    public static string? InstalledVersion(string game)
    {
        string dir = Path.Combine(game, "NightreignPvP");
        string versionFile = Path.Combine(dir, "VERSION.txt");
        if (File.Exists(versionFile))
        {
            foreach (string line in File.ReadLines(versionFile))
            {
                string[] parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 2 && parts[0].Equals("version", StringComparison.OrdinalIgnoreCase))
                {
                    string value = parts[1].TrimEnd(',').TrimStart('v');
                    if (value.Equals("local", StringComparison.OrdinalIgnoreCase) || SemanticVersion.TryParse(value, out _)) return value;
                }
            }
        }
        string manifest = Path.Combine(dir, "release.json");
        if (!File.Exists(manifest)) return null;
        try
        {
            using var json = JsonDocument.Parse(File.ReadAllText(manifest));
            string? value = json.RootElement.TryGetProperty("version", out var property) ? property.GetString() : null;
            return SemanticVersion.TryParse(value, out _) ? value : null;
        }
        catch (JsonException) { return null; }
        catch (InvalidOperationException) { return null; }
    }

    public static string? LaunchBlockReason(string? game, string? latest)
    {
        var missing = MissingFiles(game);
        if (missing.Count > 0) return "Missing " + missing[0];
        if (Process.GetProcessesByName("nightreign").Length > 0) return "The game is already running.";
        if (!OperatingSystem.IsWindows()) return "Launching through Steam Proton is not yet configured.";
        string? skip = Environment.GetEnvironmentVariable("NRPVP_SKIP_VERSION_CHECK");
        if (!string.IsNullOrEmpty(skip) && skip != "0") return null;
        string? installed = InstalledVersion(game!);
        if (string.Equals(installed, "local", StringComparison.OrdinalIgnoreCase)) return null;
        if (!SemanticVersion.TryParse(latest, out var latestVersion)) return "Could not check the latest release.";
        if (!SemanticVersion.TryParse(installed, out var installedVersion) || installedVersion.CompareTo(latestVersion) < 0) return "Nightclash needs an update.";
        return null;
    }

    public static async Task LaunchAsync(string game, string? latest)
    {
        string? skip = Environment.GetEnvironmentVariable("NRPVP_SKIP_VERSION_CHECK");
        if ((string.IsNullOrEmpty(skip) || skip == "0") && !string.Equals(InstalledVersion(game), "local", StringComparison.OrdinalIgnoreCase))
            latest = (await ReleaseInstaller.LatestAsync()).Version;
        string? reason = LaunchBlockReason(game, latest);
        if (reason is not null) throw new InvalidOperationException(reason);
        string mod = Path.Combine(game, "NightreignPvP");
        string profile = Path.Combine(mod, "nrpvp.me3.toml");
        static string TomlPath(string path) => "\"" + path.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        string text = "# Written by the Nightclash launcher. Do not edit.\nprofileVersion = \"v1\"\n\n[[supports]]\ngame = \"nightreign\"\n\n" +
            "[[natives]]\npath = " + TomlPath(Path.Combine(game, "SeamlessCoop", "nrsc.dll")) + "\nload_early = true\n\n" +
            "[[natives]]\npath = " + TomlPath(Path.Combine(mod, "nrpvp.dll")) + "\nload_after = [{ id = \"nrsc.dll\", optional = false }]\n\n" +
            "[[packages]]\nid = \"nrpvp-gamedata\"\npath = " + TomlPath(Path.Combine(mod, "gamedata")) + "\n";
        await File.WriteAllTextAsync(profile, text);
        var arguments = new List<string> { "launch", "-g", "nightreign", "-e", Path.Combine(game, "nightreign.exe"), "-p", profile };
        string extra = Path.Combine(mod, "me3-args.txt");
        if (File.Exists(extra))
            foreach (string line in File.ReadLines(extra).Where(line => !line.TrimStart().StartsWith('#')))
                arguments.AddRange(line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        await LoggedProcess.StartAsync(Path.Combine(mod, "me3", "me3.exe"), arguments, game, Path.Combine(mod, "launcher.log"), TimeSpan.FromSeconds(8));
    }
}
