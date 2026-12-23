using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Nightclash.Lab;

/// <summary>
/// Builds instance n's folder: &lt;Root&gt;\i&lt;n&gt;\game looks like the game's folder but costs almost no disk. Files are hard links to
/// the game's (the same file under a second name), folders are junctions, and only three things are real copies:
///   - nightreign.exe: each game process needs its own path (the lab finds each process by it);
///   - SeamlessCoop\: its own nrsc_settings.ini, and the game's own nrsc.dll path crashes an instance exe at startup (2026-12-07);
///   - the emulator (Emulator.Stage).
/// Next to it: the instance's me3 profile and a marker file the mod reads to name its log after the instance.
/// Staging again refreshes what changed (a game update is followed: hard links are made again).
/// </summary>
public static class Stager
{
    public const string MarkerFile = "nightclash-lab.txt";

    public static void Stage(LabConfig config, string repoRoot, int n)
    {
        string game = config.InstanceGameDir(n);
        Directory.CreateDirectory(game);
        if (!string.Equals(Path.GetPathRoot(game), Path.GetPathRoot(config.GameDir), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"{config.Root} must be on the game's drive ({Path.GetPathRoot(config.GameDir)}): hard links cannot cross drives");

        foreach (string entry in Directory.EnumerateFileSystemEntries(config.GameDir))
        {
            string name = Path.GetFileName(entry);
            string to = Path.Combine(game, name);
            bool isDirectory = Directory.Exists(entry);
            if (name.Equals("SeamlessCoop", StringComparison.OrdinalIgnoreCase))
                CopyTree(entry, to, skip: ["crashdumps", "crashpad"]);
            else if (name.Equals("Nightclash", StringComparison.OrdinalIgnoreCase) || name.Equals("NightreignPvP", StringComparison.OrdinalIgnoreCase))
                continue; // the mod a player installs (NightreignPvP up to v0.4.x), not part of the game
            else if (isDirectory)
            {
                if (!Directory.Exists(to))
                    Junction(to, entry);
            }
            else if (name.Equals("nightreign.exe", StringComparison.OrdinalIgnoreCase))
            {
                if (!File.Exists(to) || new FileInfo(to).Length != new FileInfo(entry).Length)
                    File.Copy(entry, to, overwrite: true);
            }
            else if (name.Equals("steamclient64.dll", StringComparison.OrdinalIgnoreCase) || name.Equals(MarkerFile, StringComparison.OrdinalIgnoreCase))
                continue; // never in a clean game folder; never take one from there
            else
            {
                if (File.Exists(to))
                    File.Delete(to);
                if (!CreateHardLinkW(to, entry, 0))
                    throw new IOException($"hard link {to}: Windows error {Marshal.GetLastWin32Error()}");
            }
        }

        Emulator.Stage(config, repoRoot, n);
        File.WriteAllText(Path.Combine(game, MarkerFile), $"{n} {Identities.SteamId(n)}\n");
        File.WriteAllText(config.InstanceProfile(n), Profile(config, repoRoot, n));
    }

    /// <summary>The mod DLL the instances load: the Release publish output, built by `nclab start`.</summary>
    public static string ModDll(string repoRoot) =>
        Path.Combine(repoRoot, "Source", "Nightclash.Mod", "bin", "Release", "net10.0", "win-x64", "publish", "Nightclash.Mod.dll");

    public static string GameData(string repoRoot) => Path.Combine(repoRoot, "Build", "gamedata");

    // Seamless Co-op from the instance's own folder, then the mod after it, then the game-data package.
    static string Profile(LabConfig config, string repoRoot, int n) =>
        $$"""
        # Written by nclab stage for instance {{n}} (Steam id {{Identities.SteamId(n)}}). Do not edit: staging writes it again.
        profileVersion = "v1"

        [[supports]]
        game = "nightreign"

        [[natives]]
        path = '{{Path.Combine(config.InstanceGameDir(n), "SeamlessCoop", "nrsc.dll")}}'
        load_early = true

        [[natives]]
        path = '{{ModDll(repoRoot)}}'
        load_after = [{ id = "nrsc.dll", optional = false }]
        initializer = { function = "nightclash_init" }

        [[packages]]
        id = "nightclash-gamedata"
        path = '{{GameData(repoRoot)}}'

        """;

    static void CopyTree(string from, string to, string[] skip)
    {
        Directory.CreateDirectory(to);
        foreach (string entry in Directory.EnumerateFileSystemEntries(from))
        {
            string name = Path.GetFileName(entry);
            if (skip.Any(s => s.Equals(name, StringComparison.OrdinalIgnoreCase)))
                continue;
            string target = Path.Combine(to, name);
            if (Directory.Exists(entry))
                CopyTree(entry, target, []);
            else
                File.Copy(entry, target, overwrite: true);
        }
    }

    // A junction needs no administrator rights (a symbolic link does).
    static void Junction(string link, string target)
    {
        using Process process = Process.Start(new ProcessStartInfo("cmd.exe", $"/C mklink /J \"{link}\" \"{target}\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        })!;
        string error = process.StandardError.ReadToEnd() + process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0)
            throw new IOException($"mklink /J {link}: {error.Trim()}");
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool CreateHardLinkW(string newFile, string existingFile, nint securityAttributes);
}
