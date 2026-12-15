using System.Diagnostics;

namespace Nightclash.Lab;

/// <summary>
/// `nclab doctor`: every thing a lab run needs on this PC, one line each, with what to do when it is missing.
/// </summary>
public static class Doctor
{
    public static int Run(LabConfig? config, string repoRoot)
    {
        int problems = 0;
        void Line(bool ok, string what, string fix = "")
        {
            Console.WriteLine($"  [{(ok ? "ok" : "!!")}] {what}{(ok || fix == "" ? "" : $"\n        -> {fix}")}");
            if (!ok)
                problems++;
        }

        Console.WriteLine("Nightclash Lab doctor");
        if (config is null)
        {
            Line(false, $"Source/Nightclash.Lab/{LabConfig.FileName}", "run: nclab setup");
            return 1;
        }

        Line(File.Exists(Path.Combine(config.GameDir, "nightreign.exe")), $"game: {config.GameDir}", "nclab setup --game <the game's Game folder>");
        Line(File.Exists(Path.Combine(config.GameDir, "SeamlessCoop", "nrsc.dll")), "Seamless Co-op installed in the game", "install Seamless Co-op (TECHNICAL_NOTES §1 has the pinned version)");
        Line(File.Exists(config.Me3Exe), $"me3: {config.Me3Exe}", "install me3, then nclab setup --me3 <me3.exe>");
        Line(string.Equals(Path.GetPathRoot(config.Root), Path.GetPathRoot(config.GameDir), StringComparison.OrdinalIgnoreCase),
            $"lab folder on the game's drive: {config.Root}", "nclab setup --root <a folder on the game's drive>");
        Line(Emulator.IsKnownGood(Emulator.RepoDll(repoRoot)), $"Steam emulator: {Emulator.RepoDll(repoRoot)}", "get Source/Nightclash.Lab/gbe_fork/steamclient64.dll back from git");
        Line(File.Exists(Stager.ModDll(repoRoot)), "mod built (Release publish)", "nclab start builds it, or: dotnet publish Source/Nightclash.Mod -c Release");
        Line(Directory.Exists(Stager.GameData(repoRoot)), "game-data package built (dist/csharp-gamedata)", "nclab start builds it, or: dotnet run --project Source/Nightclash.Tools -- gamedata");

        for (int n = 1; n <= Identities.Max; n++)
        {
            bool staged = File.Exists(config.InstanceExe(n)) && File.Exists(config.InstanceProfile(n));
            if (!staged)
            {
                if (n <= 4)
                    Line(false, $"instance {n} folder", $"nclab stage {n}");
                continue;
            }
            Line(true, $"instance {n} folder ({Identities.AccountName(n)}, {Identities.SteamId(n)})");
            Line(Identities.HasCharacter(n), $"instance {n} has a character ({Identities.SaveDir(n)})",
                $"nclab start {n}, then play the new-game start once in that window (a character belongs to its Steam id)");
            Line(FirewallRuleExists(n), $"instance {n} firewall rule (no Windows Firewall prompt mid-run)", "nclab firewall (asks for administrator once)");
        }

        if (Process.GetProcessesByName("steam").Length > 0)
            Console.WriteLine("  [--] Steam is open: nclab start / add close it (the emulator and the real Steam must not run together)");
        if (File.Exists(config.StatePath))
        {
            LabState state = LabState.Load(config);
            Line(state.SteamKeyBackup is null, "Steam's registry key is Steam's own", "nclab restore");
            Line(!state.GraphicsChanged || Launcher.FindRunning(config).Count > 0, "graphics settings are yours", "nclab restore");
        }
        Console.WriteLine(problems == 0 ? "All good." : $"{problems} thing(s) to fix.");
        return problems == 0 ? 0 : 1;
    }

    public static string FirewallRuleName(int n) => $"Nightclash Lab i{n}";

    public static bool FirewallRuleExists(int n)
    {
        using Process process = Process.Start(new ProcessStartInfo("netsh", $"advfirewall firewall show rule name=\"{FirewallRuleName(n)}\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
        })!;
        process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return process.ExitCode == 0;
    }
}
