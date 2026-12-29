using System.ComponentModel;
using System.Diagnostics;

namespace Nightclash.Launcher.Repositories;

/// <summary>
/// Changing the launcher's own exe. An exe cannot replace itself while it runs, so a copy of this launcher (the installer) waits for it to
/// close, puts the new one in its place and opens it. The files wait in %LOCALAPPDATA%\Nightclash\update.
/// </summary>
public static class LauncherUpdateRepository
{
    private const string InstallArgument = "--install-update";
    private const string AfterUpdateArgument = "--after-update";

    private static readonly string UpdateDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Nightclash", "update");

    /// <summary>
    /// True when the installer opened this launcher. It does not look for an update again, so one that fails never repeats without end.
    /// </summary>
    public static bool IsAfterUpdate()
    {
        return Environment.GetCommandLineArgs().Contains(AfterUpdateArgument);
    }

    /// <summary>
    /// Where the new launcher is downloaded to.
    /// </summary>
    public static string GetDownloadPath()
    {
        Directory.CreateDirectory(UpdateDirectory);
        return Path.Combine(UpdateDirectory, "new.exe");
    }

    /// <summary>
    /// Throws when Windows does not let the launcher write in its own folder.
    /// </summary>
    public static void CheckCanReplace()
    {
        string testPath = GetNewPath(Environment.ProcessPath!);
        File.WriteAllText(testPath, "");
        File.Delete(testPath);
    }

    /// <summary>
    /// Starts the installer. It waits until this launcher is closed.
    /// </summary>
    public static void StartInstaller()
    {
        string installerPath = Path.Combine(UpdateDirectory, "installer.exe");
        File.Copy(Environment.ProcessPath!, installerPath, overwrite: true);
        string[] arguments = [InstallArgument, Environment.ProcessPath!, Environment.ProcessId.ToString()];
        using Process? installer = Process.Start(new ProcessStartInfo(installerPath, arguments) { UseShellExecute = false });
    }

    /// <summary>
    /// Does the installer's work when this program was started as one. False when it is the launcher itself.
    /// </summary>
    public static bool RunInstaller(string[] arguments)
    {
        if (arguments.Length != 3 || arguments[0] != InstallArgument)
        {
            return false;
        }

        string launcherPath = arguments[1];
        WaitForExit(int.Parse(arguments[2]));
        try
        {
            ReplaceLauncher(launcherPath);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The launcher that was there is still there: it opens again and tries the next time.
        }
        try
        {
            StartLauncher(launcherPath);
        }
        catch (Win32Exception)
        {
            // Windows, or an antivirus, does not open the new one: the old one comes back.
            File.Move(GetOldPath(launcherPath), launcherPath, overwrite: true);
            StartLauncher(launcherPath);
        }
        return true;
    }

    /// <summary>
    /// Deletes what an update left behind. A file still in use goes the next time.
    /// </summary>
    public static void RemoveUpdateFiles()
    {
        try
        {
            File.Delete(GetOldPath(Environment.ProcessPath!));
            if (Directory.Exists(UpdateDirectory))
            {
                Directory.Delete(UpdateDirectory, recursive: true);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static void StartLauncher(string launcherPath)
    {
        using Process? launcher = Process.Start(new ProcessStartInfo(launcherPath, [AfterUpdateArgument]) { UseShellExecute = false });
    }

    private static void WaitForExit(int processId)
    {
        TimeSpan longestWait = TimeSpan.FromSeconds(30);

        try
        {
            using Process launcher = Process.GetProcessById(processId);
            launcher.WaitForExit(longestWait);
        }
        catch (ArgumentException)
        {
            // It is closed already.
        }
    }

    /// <summary>
    /// The new exe is copied next to the launcher first: the change itself is only two renames, and the first is undone when the second fails.
    /// </summary>
    private static void ReplaceLauncher(string launcherPath)
    {
        string newPath = GetNewPath(launcherPath);
        string oldPath = GetOldPath(launcherPath);
        File.Copy(GetDownloadPath(), newPath, overwrite: true);
        try
        {
            MoveLauncher(launcherPath, oldPath);
            try
            {
                File.Move(newPath, launcherPath);
            }
            catch
            {
                File.Move(oldPath, launcherPath);
                throw;
            }
        }
        catch
        {
            File.Delete(newPath);
            throw;
        }
    }

    /// <summary>
    /// Windows, or an antivirus, can hold the exe for a moment after it closes.
    /// </summary>
    private static void MoveLauncher(string launcherPath, string oldPath)
    {
        const int Tries = 20;
        const int WaitMs = 250;

        for (int attempt = 1; ; attempt++)
        {
            try
            {
                File.Move(launcherPath, oldPath, overwrite: true);
                return;
            }
            catch (Exception error) when (attempt < Tries && error is (IOException or UnauthorizedAccessException))
            {
                Thread.Sleep(WaitMs);
            }
        }
    }

    private static string GetNewPath(string launcherPath)
    {
        return launcherPath + ".new";
    }

    private static string GetOldPath(string launcherPath)
    {
        return launcherPath + ".old";
    }
}
