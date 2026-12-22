using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Nightclash.Lab;

/// <summary>
/// Starts, finds and stops instances. One instance starts at a time (Steam's registry key is global):
///   1. point the key at the instance's emulator, start the game through me3 with the instance's profile;
///   2. wait until the game has loaded that emulator DLL (proof of its identity), then put the key back;
///   3. wait until the mod logs "game found" (me3 attaching to two games at once crashed the second, 2026-12-07);
///   4. close the two blockers in it (GameHandles), so the next game can start.
/// </summary>
public static class Launcher
{
    public sealed record Running(int N, Process Process);

    /// <summary>The instances whose game is running, found by the path of their nightreign.exe copy.</summary>
    public static List<Running> FindRunning(LabConfig config)
    {
        var found = new List<Running>();
        foreach (Process process in Process.GetProcessesByName("nightreign"))
        {
            string? path = ImagePath(process);
            for (int n = 1; n <= Identities.Max && path is not null; n++)
                if (string.Equals(path, config.InstanceExe(n), StringComparison.OrdinalIgnoreCase))
                    found.Add(new Running(n, process));
        }
        return [.. found.OrderBy(running => running.N)];
    }

    /// <summary>Any nightreign.exe that is not a lab instance (the real game): the lab never starts next to it.</summary>
    public static bool RealGameRunning(LabConfig config) =>
        Process.GetProcessesByName("nightreign").Any(process => !FindRunning(config).Any(running => running.Process.Id == process.Id));

    public static void Start(LabConfig config, string repoRoot, LabState state, int n)
    {
        string exe = config.InstanceExe(n);
        string emulator = Path.Combine(config.InstanceGameDir(n), "steamclient64.dll");
        string logs = Path.GetDirectoryName(Stager.ModDll(repoRoot))!;
        Console.WriteLine($"Starting instance {n} (Steam id {Identities.SteamId(n)})...");

        state.SteamKeyBackup ??= SteamKey.Read();
        state.Save(config);
        Process? game = null;
        try
        {
            SteamKey.PointAt(emulator);
            DateTime launchedAt = DateTime.Now;
            Process.Start(new ProcessStartInfo(config.Me3Exe,
                $"launch -g nightreign -e \"{exe}\" -p \"{config.InstanceProfile(n)}\" --skip-steam-init true --no-boot-boost true")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
            });

            // 2. The emulator DLL in the game's module list, from the instance's own folder (up to 60 s).
            game = WaitFor(TimeSpan.FromSeconds(60), () =>
            {
                Process? process = Process.GetProcessesByName("nightreign")
                    .FirstOrDefault(p => string.Equals(ImagePath(p), exe, StringComparison.OrdinalIgnoreCase));
                return process is not null && HasModule(process, emulator) ? process : null;
            }) ?? throw new InvalidOperationException($"instance {n} did not load its emulated Steam within 60 s (did the game crash?)");

            // 3. The mod is up in this game (up to 90 s): its log for this instance says so.
            bool modUp = WaitFor(TimeSpan.FromSeconds(90), () =>
                new DirectoryInfo(logs).EnumerateFiles($"nightclash-i{n}-*.log")
                    .Any(log => log.CreationTime >= launchedAt && ReadShared(log.FullName).Contains("game found")) ? (object)true : null) is not null;
            if (!modUp)
                throw new InvalidOperationException($"instance {n} started but its mod log (nightclash-i{n}-*.log) never said 'game found' within 90 s");
        }
        finally
        {
            if (state.SteamKeyBackup is { } saved)
            {
                SteamKey.Restore(saved);
                state.SteamKeyBackup = null;
                state.Save(config);
            }
        }

        // 4. The blockers (up to 30 s).
        bool mutexClosed = false, sectionClosed = false;
        DateTime deadline = DateTime.Now.AddSeconds(30);
        while (!(mutexClosed && sectionClosed) && DateTime.Now < deadline)
        {
            foreach (string name in GameHandles.CloseBlockers(game.Id))
            {
                mutexClosed |= name.EndsWith("SekiroMutex", StringComparison.OrdinalIgnoreCase);
                sectionClosed |= name.Contains("DEARXAN_", StringComparison.Ordinal);
            }
            if (!(mutexClosed && sectionClosed))
                Thread.Sleep(1000);
        }
        if (!(mutexClosed && sectionClosed))
            throw new InvalidOperationException($"instance {n}: could not close the blockers (mutex: {mutexClosed}, dearxan section: {sectionClosed})");

        SetTitle(game, $"Nightclash Lab i{n} ({Identities.AccountName(n)}, {Identities.SteamId(n)})");
        Console.WriteLine($"Instance {n} is up (pid {game.Id}).");
    }

    public static void Stop(Running running)
    {
        try
        {
            running.Process.Kill();
            running.Process.WaitForExit(15000);
            Console.WriteLine($"Instance {running.N} stopped.");
        }
        catch (InvalidOperationException)
        {
            // it had already exited
        }
    }

    static T? WaitFor<T>(TimeSpan timeout, Func<T?> probe) where T : class
    {
        DateTime deadline = DateTime.Now + timeout;
        while (DateTime.Now < deadline)
        {
            Thread.Sleep(500);
            T? result = probe();
            if (result is not null)
                return result;
        }
        return null;
    }

    static bool HasModule(Process process, string path)
    {
        try
        {
            process.Refresh();
            return process.Modules.Cast<ProcessModule>().Any(module => string.Equals(module.FileName, path, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return false; // the process can refuse to list its modules for a moment while it starts
        }
    }

    static string? ImagePath(Process process)
    {
        try
        {
            return process.MainModule?.FileName;
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return null;
        }
    }

    static string ReadShared(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
        catch (IOException)
        {
            return "";
        }
    }

    // The window title says which instance it is; the game may set its own title again later.
    static void SetTitle(Process game, string title)
    {
        game.Refresh();
        if (game.MainWindowHandle != 0)
            SetWindowTextW(game.MainWindowHandle, title);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern bool SetWindowTextW(nint window, string text);
}
