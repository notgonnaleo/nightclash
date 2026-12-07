using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Nightclash;

internal static class ClientUpdater
{
    private const string HelperArgument = "--nightclash-apply-update";
    private const string CleanupArgument = "--nightclash-cleanup-update";
    private static readonly string UpdateRoot = Path.Combine(Path.GetTempPath(), "Nightclash-updates");

    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("SingleFile", "IL3000", Justification = "An empty assembly location identifies the supported single-file deployment.")]
    public static bool IsSupported(ClientRelease? update)
    {
        if (update is null || !OperatingSystem.IsWindows() || !string.IsNullOrEmpty(Assembly.GetEntryAssembly()?.Location)) return false;
        string? rid = RuntimeInformation.ProcessArchitecture switch { Architecture.X64 => "win-x64", Architecture.Arm64 => "win-arm64", _ => null };
        var assembly = Assembly.GetEntryAssembly();
        string? current = assembly?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!SemanticVersion.TryParse(current, out var installed)) return false;
        return rid == update.RuntimeIdentifier && SemanticVersion.TryParse(update.Version, out var available) && available.CompareTo(installed) > 0;
    }

    public static async Task PrepareAsync(ReleaseManifest release, IProgress<double>? progress)
    {
        var update = release.Client;
        if (!IsSupported(update)) throw new InvalidOperationException("No compatible launcher update is available.");
        string target = Environment.ProcessPath ?? throw new InvalidOperationException("Could not locate the launcher executable.");
        string work = Path.Combine(UpdateRoot, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        bool helperStarted = false;
        try
        {
            string payload = Path.Combine(work, "payload.exe");
            string helper = Path.Combine(work, "helper.exe");
            await ReleaseInstaller.DownloadAssetAsync(release, update!.Asset, payload, progress);
            File.Copy(target, helper);
            string originalHash;
            using (var copiedLauncher = File.OpenRead(helper)) originalHash = Convert.ToHexString(SHA256.HashData(copiedLauncher));
            var start = new ProcessStartInfo(helper) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = work };
            foreach (string arg in new[] { HelperArgument, target, payload, update.Asset.Sha256, originalHash, Environment.ProcessId.ToString() }) start.ArgumentList.Add(arg);
            using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start the update helper.");
            helperStarted = true;
        }
        finally { if (!helperStarted && Directory.Exists(work)) Directory.Delete(work, true); }
    }

    public static bool RunHelper(string[] args)
    {
        if (args.Length == 0 || args[0] != HelperArgument) return false;
        if (args.Length != 6 || !int.TryParse(args[5], out int parentId) || parentId <= 0) return true;
        string target = Path.GetFullPath(args[1]);
        string payload = Path.GetFullPath(args[2]);
        string? helperDirectory = Path.GetDirectoryName(Environment.ProcessPath);
        if (helperDirectory is null || !string.Equals(Path.GetDirectoryName(payload), helperDirectory, StringComparison.OrdinalIgnoreCase)) return true;
        bool parentClosed = false;
        try
        {
            WaitForExit(parentId, TimeSpan.FromSeconds(60));
            parentClosed = true;
            ApplyPayload(target, payload, () =>
            {
                var restart = new ProcessStartInfo(target) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(target)! };
                restart.ArgumentList.Add("--skip-auto-update");
                restart.ArgumentList.Add(CleanupArgument);
                restart.ArgumentList.Add(Path.GetDirectoryName(payload)!);
                restart.ArgumentList.Add(Environment.ProcessId.ToString());
                using var process = Process.Start(restart) ?? throw new InvalidOperationException("Could not restart the launcher.");
            }, args[3], args[4]);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception or TimeoutException)
        {
            try { File.WriteAllText(target + ".update-error.log", ex.ToString()); } catch (Exception logError) when (logError is IOException or UnauthorizedAccessException) { }
            if (parentClosed)
                try
                {
                    var restart = new ProcessStartInfo(target) { UseShellExecute = false, ArgumentList = { "--skip-auto-update", "--nightclash-update-failed", CleanupArgument, Path.GetDirectoryName(payload)!, Environment.ProcessId.ToString() } };
                    using var restarted = Process.Start(restart);
                }
                catch (Exception restartError) when (restartError is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        }
        return true;
    }

    internal static void ApplyPayload(string target, string payload, Action restart, string? expectedPayloadHash = null, string? expectedTargetHash = null)
    {
        string staged = target + ".update-" + Guid.NewGuid().ToString("N");
        string backup = target + ".previous-" + Guid.NewGuid().ToString("N");
        File.Copy(payload, staged, false);
        bool renamed = false;
        try
        {
            if (expectedPayloadHash is not null)
            {
                using var stream = File.OpenRead(staged);
                if (!Convert.ToHexString(SHA256.HashData(stream)).Equals(expectedPayloadHash, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Launcher update checksum differs.");
            }
            if (expectedTargetHash is not null)
            {
                using var stream = File.OpenRead(target);
                if (!Convert.ToHexString(SHA256.HashData(stream)).Equals(expectedTargetHash, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("The launcher changed while the update was being prepared.");
            }
            for (int attempt = 0; attempt < 40; attempt++)
            {
                try { File.Move(target, backup); renamed = true; break; }
                catch (IOException) when (attempt < 39) { Thread.Sleep(250); }
            }
            File.Move(staged, target);
            try { restart(); }
            catch
            {
                File.Move(target, staged);
                File.Move(backup, target);
                renamed = false;
                throw;
            }
        }
        catch
        {
            if (renamed && !File.Exists(target) && File.Exists(backup)) File.Move(backup, target);
            throw;
        }
        finally { if (File.Exists(staged)) File.Delete(staged); }
    }

    private static void WaitForExit(int pid, TimeSpan timeout)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            if (!process.WaitForExit((int)timeout.TotalMilliseconds)) throw new TimeoutException("The previous launcher did not close.");
        }
        catch (ArgumentException) { }
    }

    public static void ScheduleCleanup(string[] args)
    {
        int index = Array.IndexOf(args, CleanupArgument);
        if (index < 0 || index + 2 >= args.Length || !int.TryParse(args[index + 2], out int helperId) || helperId <= 0) return;
        string work = Path.GetFullPath(args[index + 1]);
        string root = Path.GetFullPath(UpdateRoot).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!string.Equals(Path.GetDirectoryName(work)?.TrimEnd(Path.DirectorySeparatorChar), root.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase) || !Guid.TryParseExact(Path.GetFileName(work), "N", out _)) return;
        _ = Task.Run(() =>
        {
            try
            {
                WaitForExit(helperId, TimeSpan.FromSeconds(30));
                if (Directory.Exists(work) && (File.GetAttributes(work) & FileAttributes.ReparsePoint) == 0) Directory.Delete(work, true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or TimeoutException) { }
        });
    }
}
