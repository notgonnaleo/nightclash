namespace Nightclash.Launcher.Repositories;

/// <summary>
/// What made the launcher close by mistake, one file each time: %LOCALAPPDATA%\Nightclash\crashes.
/// </summary>
public static class CrashRepository
{
    private static readonly string CrashDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Nightclash", "crashes");

    /// <summary>
    /// Saves the error that is closing the launcher. The player's Windows name is taken out of the paths.
    /// </summary>
    public static void AddCrash(string launcherVersion, string error)
    {
        DateTime now = DateTime.UtcNow;
        string userDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string text = $"""
            Nightclash Launcher {launcherVersion}
            {now:yyyy-MM-dd HH:mm:ss} UTC
            {Environment.OSVersion}

            {error}
            """;
        try
        {
            Directory.CreateDirectory(CrashDirectory);
            string path = Path.Combine(CrashDirectory, $"launcher-crash-{now:yyyy-MM-dd_HH-mm-ss}.log");
            File.WriteAllText(path, text.Replace(userDirectory, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            // It is closing already: there is nothing else to do.
        }
    }

    /// <summary>
    /// The crashes that were not sent yet.
    /// </summary>
    public static List<FileInfo> GetCrashes()
    {
        DirectoryInfo directory = new(CrashDirectory);
        return directory.Exists ? directory.EnumerateFiles("launcher-crash-*.log").ToList() : [];
    }

    /// <summary>
    /// Deletes a crash that was sent. One that Windows does not let go of is sent again the next time.
    /// </summary>
    public static void DeleteCrash(FileInfo crash)
    {
        try
        {
            crash.Delete();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
    }
}
