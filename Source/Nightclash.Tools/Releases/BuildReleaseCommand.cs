using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using Nightclash.Shared.Models;
using Nightclash.Tools.GameData;

namespace Nightclash.Tools.Releases;

/// <summary>
/// Builds the files of a release, in Releases/(version): Nightclash.zip (the mod, the game data and me3), its release.json, and
/// the mod's .pdb, which stays with us to read the players' crash reports. It only builds: nothing is published.
/// </summary>
public static class BuildReleaseCommand
{
    public const string DefaultMe3Directory = @"Z:\Tools\me3";

    /// <summary>
    /// Builds everything from zero, so a release never takes a file from an older build.
    /// </summary>
    public static void Run(string repoRoot, BuildReleaseOptions options)
    {
        // The mod's folder inside the zip: the one the launcher installs (GameFilesRepository.GetModDirectory).
        const string ModDirectoryName = "NightreignPvP";

        CheckVersion(options.Version);
        string apiUrl = GetApiUrl(options.ApiUrl);
        CheckMe3(options.Me3Directory);

        string releaseDirectory = Path.Combine(repoRoot, "Releases", options.Version);
        string buildDirectory = Path.Combine(releaseDirectory, "build");
        string zipDirectory = Path.Combine(releaseDirectory, "zip");
        if (Directory.Exists(releaseDirectory))
        {
            Directory.Delete(releaseDirectory, recursive: true);
        }

        GameDataCommand.Run(repoRoot, options.UnpackedDirectory, options.EsdToolPath);
        string publishDirectory = PublishMod(repoRoot, options.Version, apiUrl, buildDirectory);
        CopyZipFiles(repoRoot, publishDirectory, options.Me3Directory, Path.Combine(zipDirectory, ModDirectoryName));

        string zipPath = Path.Combine(releaseDirectory, "Nightclash.zip");
        ZipFile.CreateFromDirectory(zipDirectory, zipPath);
        WriteReleaseJson(repoRoot, options.Version, zipPath, Path.Combine(releaseDirectory, "release.json"));
        File.Copy(Path.Combine(publishDirectory, "Nightclash.Mod.pdb"), Path.Combine(releaseDirectory, "Nightclash.Mod.pdb"));

        Directory.Delete(zipDirectory, recursive: true);
        Directory.Delete(buildDirectory, recursive: true);

        Console.WriteLine($"release {options.Version} ready: {releaseDirectory}");
        Console.WriteLine($"Nightclash.zip: {new FileInfo(zipPath).Length / (1024.0 * 1024):F1} MB");
    }

    private static void CheckVersion(string version)
    {
        const int MaxLength = 32; // what the server takes as a player's mod version

        // The same form the server asks for (ReleaseEndpoints).
        // A necessary evil, I hate you so fucking much this Regex looks like dogshit but I have too much other stuff to worry about right now. I WILL COME BACK..
        if (!Regex.IsMatch(version, @"^[0-9]+\.[0-9]+\.[0-9]+(-beta\.[0-9]+)?\z") || version.Length > MaxLength)
        {
            throw new ArgumentException($"bad version \"{version}\": use 0.5.0 for a stable or 0.5.0-beta.1 for a beta");
        }
    }

    /// <summary>
    /// The API's address, checked: a mod that talks to localhost or to nothing must never reach a player.
    /// </summary>
    private static string GetApiUrl(string? apiUrl)
    {
        if (string.IsNullOrWhiteSpace(apiUrl))
        {
            throw new InvalidOperationException("Server:NightclashApiUrl is not set (user secrets locally, env var Server__NightclashApiUrl on GitHub)");
        }
        if (!Uri.TryCreate(apiUrl, UriKind.Absolute, out Uri? address) || address.Scheme != Uri.UriSchemeHttps || address.IsLoopback)
        {
            throw new InvalidOperationException("Server:NightclashApiUrl must be the server's https address, never localhost");
        }
        return apiUrl;
    }

    /// <summary>
    /// Only the me3 the mod is tested with goes to the players.
    /// </summary>
    private static void CheckMe3(string me3Directory)
    {
        const string Me3Version = "0.11.0";

        Dictionary<string, string> hashes = new()
        {
            ["me3.exe"] = "F0282DCEE40DFC81CF46F9C18CDFF8D7EFDC4C2A6C927CC08810F80B41FFD8D3",
            ["me3-launcher.exe"] = "CC43063704FF14333186A54DA0336F1AD0DF99EE9348805FFD4991D26C9F8A70",
            ["me3_mod_host.dll"] = "A18A8BA5E65FD8EEF0797F8B028824FC8810AC1DA5248E7BA8CFC2D22381F70F",
        };

        foreach (KeyValuePair<string, string> file in hashes)
        {
            string path = Path.Combine(me3Directory, "bin", file.Key);
            if (!File.Exists(path))
            {
                throw new FileNotFoundException($"me3 file not found: {path}");
            }
            if (GetSha256(path) != file.Value)
            {
                throw new InvalidDataException($"{path} is not from me3 {Me3Version}, the version the mod is tested with");
            }
        }
    }

    /// <summary>
    /// Compiles the mod in a folder of its own, so the F5 build in bin\Release is left alone. Returns the folder with the dll.
    /// </summary>
    private static string PublishMod(string repoRoot, string version, string apiUrl, string buildDirectory)
    {
        string publishDirectory = Path.Combine(buildDirectory, "mod");
        string[] arguments =
        [
            "publish", Path.Combine(repoRoot, "Source", "Nightclash.Mod", "Nightclash.Mod.csproj"),
            "-c", "Release",
            "-o", publishDirectory,
            "--artifacts-path", Path.Combine(buildDirectory, "artifacts"),
            $"-p:Version={version}",
            $"-p:NightclashApiUrl={apiUrl}",
        ];

        using Process process = Process.Start(new ProcessStartInfo("dotnet", arguments) { UseShellExecute = false })!;
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"the mod did not compile (exit {process.ExitCode})");
        }
        return publishDirectory;
    }

    private static void CopyZipFiles(string repoRoot, string publishDirectory, string me3Directory, string modDirectory)
    {
        string me3Target = Path.Combine(modDirectory, "me3");
        Directory.CreateDirectory(me3Target);

        File.Copy(Path.Combine(publishDirectory, "Nightclash.Mod.dll"), Path.Combine(modDirectory, "Nightclash.Mod.dll"));
        File.Copy(Path.Combine(repoRoot, "LICENSE"), Path.Combine(modDirectory, "LICENSE.txt"));
        foreach (string file in new[] { @"bin\me3.exe", @"bin\me3-launcher.exe", @"bin\me3_mod_host.dll", "LICENSE-MIT", "LICENSE-APACHE" })
        {
            File.Copy(Path.Combine(me3Directory, file), Path.Combine(me3Target, Path.GetFileName(file)));
        }

        string gameData = Path.Combine(repoRoot, "Build", "gamedata");
        foreach (string file in Directory.EnumerateFiles(gameData, "*", SearchOption.AllDirectories))
        {
            string target = Path.Combine(modDirectory, "gamedata", Path.GetRelativePath(gameData, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
    }

    /// <summary>
    /// What the launcher and the server read about the release. The notes are Source/Nightclash.Mod/PATCH_NOTES.txt.
    /// </summary>
    private static void WriteReleaseJson(string repoRoot, string version, string zipPath, string releaseJsonPath)
    {
        // The Seamless Co-op the mod is tested with, and its nrsc.dll. Change both together.
        const string SeamlessCoopVersion = "1.1.3";
        const string SeamlessCoopSha256 = "243EEC929A97B71E1E2E3B4215778B89C37D629436B8DD5403E830593D3CE24E";

        ModRelease release = new()
        {
            Version = version,
            Channel = version.Contains("-beta.") ? ReleaseChannel.Beta : ReleaseChannel.Stable,
            Published = DateOnly.FromDateTime(DateTime.UtcNow),
            Notes = File.ReadAllText(Path.Combine(repoRoot, "Source", "Nightclash.Mod", "PATCH_NOTES.txt")).Trim(),
            Zip = new ReleaseFile
            {
                Name = Path.GetFileName(zipPath),
                Sha256 = GetSha256(zipPath),
                Size = new FileInfo(zipPath).Length,
            },
            SeamlessCoop = new ReleaseSeamlessCoop
            {
                Version = SeamlessCoopVersion,
                NrscSha256 = SeamlessCoopSha256,
            },
        };

        JsonSerializerOptions options = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };
        File.WriteAllText(releaseJsonPath, JsonSerializer.Serialize(release, options));
    }

    private static string GetSha256(string path)
    {
        using FileStream file = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(file));
    }
}
