using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Nightclash.Lab;

/// <summary>
/// The commands of `nclab` (Program lists them). Each one prints what it does in plain words.
/// </summary>
public static class Commands
{
    public static int Setup(string repoRoot, LabConfig? existing, string[] args)
    {
        LabConfig config = existing ?? new LabConfig();
        int count = 4;
        for (int i = 0; i < args.Length; i++)
        {
            string value = i + 1 < args.Length ? args[i + 1] : throw new ArgumentException($"{args[i]} needs a value");
            switch (args[i])
            {
                case "--game": config.GameDir = Path.GetFullPath(value); i++; break;
                case "--root": config.Root = Path.GetFullPath(value); i++; break;
                case "--me3": config.Me3Exe = Path.GetFullPath(value); i++; break;
                case "--count": count = Math.Clamp(int.Parse(value), 1, Identities.Max); i++; break;
                default: throw new ArgumentException($"setup does not know {args[i]}");
            }
        }

        if (config.GameDir == "")
            config.GameDir = Discovery.FindGameDir() ?? throw new InvalidOperationException("the game was not found in Steam's libraries: nclab setup --game <its Game folder>");
        if (config.Me3Exe == "")
            config.Me3Exe = Discovery.FindMe3() ?? throw new InvalidOperationException("me3 was not found: install it, or nclab setup --me3 <me3.exe>");
        if (config.Root == "")
            config.Root = Discovery.DefaultRoot(config.GameDir);
        Console.WriteLine($"Game:       {config.GameDir}\nme3:        {config.Me3Exe}\nLab folder: {config.Root}");
        Directory.CreateDirectory(config.Root);
        config.Save(repoRoot);

        Emulator.Check(repoRoot);

        for (int n = 1; n <= count; n++)
        {
            Stager.Stage(config, repoRoot, n);
            Console.WriteLine($"Instance {n}: {config.InstanceDir(n)}");
        }
        Console.WriteLine();
        return Doctor.Run(config, repoRoot);
    }

    public static int Stage(string repoRoot, LabConfig config, string[] args)
    {
        Emulator.Check(repoRoot);
        IEnumerable<int> which = args.Length > 0 ? args.Select(int.Parse)
            : Enumerable.Range(1, Identities.Max).Where(n => File.Exists(config.InstanceExe(n)));
        HashSet<int> running = [.. Launcher.FindRunning(config).Select(r => r.N)];
        foreach (int n in which)
        {
            if (running.Contains(n))
            {
                Console.WriteLine($"Instance {n} is running: left as it is.");
                continue;
            }
            Stager.Stage(config, repoRoot, n);
            Console.WriteLine($"Instance {n} staged: {config.InstanceDir(n)}");
        }
        return 0;
    }

    public static int Start(string repoRoot, LabConfig config, string[] args)
    {
        if (args.Length == 0 || !int.TryParse(args[0], out int count) || count is < 1 or > Identities.Max)
            throw new ArgumentException($"start needs how many instances (1 to {Identities.Max})");
        if (Launcher.FindRunning(config).Count > 0 || Launcher.RealGameRunning(config))
            throw new InvalidOperationException("a game is running (it also locks the mod DLL, so the build would fail): close it, or use nclab add");
        if (!args.Contains("--no-build"))
            Build(repoRoot);
        return Launch(repoRoot, config, Enumerable.Range(1, count), args.Contains("--close-apps"));
    }

    public static int Add(string repoRoot, LabConfig config, string[] args)
    {
        if (args.Length == 0 || !int.TryParse(args[0], out int count) || count < 1)
            throw new ArgumentException("add needs how many more instances");
        if (Launcher.RealGameRunning(config))
            throw new InvalidOperationException("the real game is running: close it first");
        HashSet<int> running = [.. Launcher.FindRunning(config).Select(r => r.N)];
        int[] next = [.. Enumerable.Range(1, Identities.Max).Where(n => !running.Contains(n)).Take(count)];
        if (next.Length < count)
            throw new InvalidOperationException($"at most {Identities.Max} instances: {running.Count} already run");
        if (!File.Exists(Stager.ModDll(repoRoot)))
            throw new InvalidOperationException("the mod is not built yet: use nclab start the first time");
        return Launch(repoRoot, config, next, closeApps: false);
    }

    static int Launch(string repoRoot, LabConfig config, IEnumerable<int> instances, bool closeApps)
    {
        Emulator.Check(repoRoot);
        CloseSteam();
        if (closeApps)
            CloseApps();
        LabState state = LabState.Load(config);
        state.GraphicsChanged = true;
        state.Save(config);
        Console.WriteLine($"Free RAM {FreeRamGb():N1} GB (each game takes about 4 to 7 GB).");
        foreach (int n in instances)
        {
            Stager.Stage(config, repoRoot, n);
            // Before EVERY game: a running or closing game writes its own settings into the shared file (2026-12-15: instance 2
            // wrote a 3440x1440 borderless, MAX quality file on quit), and the next game would start with them.
            Graphics.Prepare();
            Launcher.Start(config, repoRoot, state, n);
        }
        if (instances.Any(n => !Identities.HasCharacter(n)))
            Console.WriteLine("A new Steam id has no character yet: play the new-game start once in its window.");
        Console.WriteLine("Done. `nclab add <k>` starts more, `nclab stop all` closes them and puts your window settings back.");
        return 0;
    }

    public static int Stop(LabConfig config, string[] args)
    {
        List<Launcher.Running> running = Launcher.FindRunning(config);
        string which = args.Length > 0 ? args[0] : "all";
        foreach (Launcher.Running instance in running.Where(r => which == "all" || r.N.ToString() == which))
            Launcher.Stop(instance);
        if (Launcher.FindRunning(config).Count == 0)
            return Restore(config);
        return 0;
    }

    public static int List(LabConfig config)
    {
        List<Launcher.Running> running = Launcher.FindRunning(config);
        if (running.Count == 0)
            Console.WriteLine("No instance is running.");
        foreach (Launcher.Running instance in running)
        {
            instance.Process.Refresh();
            Console.WriteLine($"  i{instance.N}  pid {instance.Process.Id,-6}  {Identities.AccountName(instance.N)}  {Identities.SteamId(instance.N)}  " +
                              $"{instance.Process.WorkingSet64 / (1024 * 1024 * 1024.0):N1} GB  {(instance.Process.Responding ? "" : "NOT RESPONDING")}");
        }
        return 0;
    }

    public static int Restore(LabConfig config)
    {
        if (Launcher.FindRunning(config).Count > 0)
            throw new InvalidOperationException("instances are still running: nclab stop all");
        LabState state = LabState.Load(config);
        if (state.SteamKeyBackup is { } saved)
        {
            SteamKey.Restore(saved);
            Console.WriteLine("Steam's registry key put back.");
        }
        Graphics.Restore();
        new LabState().Save(config);
        return 0;
    }

    /// <summary>Puts Steam's key back when an earlier run died while an instance was starting (nothing is starting now).</summary>
    public static void RecoverSteamKey(LabConfig config)
    {
        if (!File.Exists(config.StatePath))
            return;
        LabState state = LabState.Load(config);
        if (state.SteamKeyBackup is not { } saved)
            return;
        SteamKey.Restore(saved);
        state.SteamKeyBackup = null;
        state.Save(config);
        Console.WriteLine("An earlier run stopped while an instance was starting: Steam's registry key is put back.");
    }

    public static int Firewall(LabConfig config)
    {
        var script = new StringBuilder("$ErrorActionPreference = 'Stop'\n");
        int[] staged = [.. Enumerable.Range(1, Identities.Max).Where(n => File.Exists(config.InstanceExe(n)))];
        if (staged.Length == 0)
            throw new InvalidOperationException("no instance folder yet: run nclab setup");
        foreach (int n in staged)
        {
            string name = Doctor.FirewallRuleName(n);
            script.Append($"Remove-NetFirewallRule -DisplayName '{name}' -ErrorAction SilentlyContinue\n");
            script.Append($"New-NetFirewallRule -DisplayName '{name}' -Direction Inbound -Action Block -Program '{config.InstanceExe(n)}' | Out-Null\n");
        }
        Console.WriteLine($"Adding a block-inbound rule for instances {string.Join(", ", staged)}: Windows asks for administrator once.");
        string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script.ToString()));
        using Process process = Process.Start(new ProcessStartInfo("powershell.exe", $"-NoProfile -EncodedCommand {encoded}")
        {
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden,
        })!;
        process.WaitForExit();
        bool ok = staged.All(Doctor.FirewallRuleExists);
        Console.WriteLine(ok ? "Firewall rules in place." : "Some rules are missing (was the administrator prompt declined?).");
        return ok ? 0 : 1;
    }

    static void Build(string repoRoot)
    {
        Console.WriteLine("Building the game data and the mod...");
        RunVisible("dotnet", $"run --project \"{Path.Combine(repoRoot, "Source", "Nightclash.Tools")}\" -- gamedata");
        RunVisible("dotnet", $"publish \"{Path.Combine(repoRoot, "Source", "Nightclash.Mod", "Nightclash.Mod.csproj")}\" -c Release");
    }

    static void RunVisible(string exe, string arguments)
    {
        using Process process = Process.Start(new ProcessStartInfo(exe, arguments) { UseShellExecute = false })!;
        process.WaitForExit();
        if (process.ExitCode != 0)
            throw new InvalidOperationException($"{exe} {arguments} failed (exit {process.ExitCode})");
    }

    // The emulator and the real Steam must not run together: a game that misses the emulator would reach the real account.
    static void CloseSteam()
    {
        Process? steam = Process.GetProcessesByName("steam").FirstOrDefault();
        if (steam is null)
            return;
        string? path = steam.MainModule?.FileName;
        if (path is not null)
            Process.Start(path, "-shutdown");
        DateTime deadline = DateTime.Now.AddSeconds(30);
        while (Process.GetProcessesByName("steam").Length > 0 && DateTime.Now < deadline)
            Thread.Sleep(500);
        if (Process.GetProcessesByName("steam").Length > 0)
            throw new InvalidOperationException("Steam did not close within 30 s: close it yourself, then run this again");
        Console.WriteLine("Steam closed.");
    }

    // --close-apps: frees RAM for four or more games.
    static void CloseApps()
    {
        foreach (string name in new[] { "Discord", "WhatsApp", "WhatsApp.Root" })
            foreach (Process process in Process.GetProcessesByName(name))
            {
                try
                {
                    process.Kill();
                    Console.WriteLine($"{name} closed.");
                }
                catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                }
            }
    }

    static double FreeRamGb()
    {
        var status = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        return GlobalMemoryStatusEx(ref status) ? status.AvailablePhysical / (1024.0 * 1024 * 1024) : 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MemoryStatus
    {
        public uint Length, MemoryLoad;
        public ulong TotalPhysical, AvailablePhysical, TotalPageFile, AvailablePageFile, TotalVirtual, AvailableVirtual, AvailableExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
}
