using Nightclash.Shared.Models;

namespace Nightclash.Tools.Releases;

/// <summary>
/// Builds the files of a launcher release, in Releases/launcher/(version): Nightclash-Launcher.exe (one file, nothing to install), its
/// release.json, and its .pdb, which stays with us. It only builds: nothing is published.
/// </summary>
public static class BuildLauncherCommand
{
    /// <summary>
    /// Builds everything from zero, so a release never takes a file from an older build.
    /// </summary>
    public static void Run(string repoRoot, string version, string? apiUrl)
    {
        // The name of the old launcher's download: the links on the site and on GitHub keep working.
        const string ExeName = "Nightclash-Launcher.exe";

        ReleaseBuild.CheckVersion(version);
        string checkedApiUrl = ReleaseBuild.GetApiUrl(apiUrl);

        string launcherDirectory = Path.Combine(repoRoot, "Source", "Nightclash.Launcher");
        string releaseDirectory = Path.Combine(repoRoot, "Releases", "launcher", version);
        string buildDirectory = Path.Combine(releaseDirectory, "build");
        if (Directory.Exists(releaseDirectory))
        {
            Directory.Delete(releaseDirectory, recursive: true);
        }

        // One exe with .NET and every library inside, so the player installs nothing else.
        string[] oneFile =
        [
            "-r", "win-x64",
            "--self-contained", "true",
            "-p:PublishSingleFile=true",
            "-p:IncludeNativeLibrariesForSelfExtract=true",
            "-p:EnableCompressionInSingleFile=true",
        ];
        string project = Path.Combine(launcherDirectory, "Nightclash.Launcher.csproj");
        string publishDirectory = ReleaseBuild.PublishProject(project, version, checkedApiUrl, buildDirectory, oneFile);

        string exePath = Path.Combine(releaseDirectory, ExeName);
        File.Copy(Path.Combine(publishDirectory, "Nightclash.Launcher.exe"), exePath);
        File.Copy(Path.Combine(publishDirectory, "Nightclash.Launcher.pdb"), Path.Combine(releaseDirectory, "Nightclash.Launcher.pdb"));

        LauncherRelease release = new()
        {
            Version = version,
            Channel = ReleaseBuild.GetChannel(version),
            Published = DateOnly.FromDateTime(DateTime.UtcNow),
            Notes = File.ReadAllText(Path.Combine(launcherDirectory, "PATCH_NOTES.txt")).Trim(),
            File = ReleaseBuild.GetReleaseFile(exePath),
        };
        ReleaseBuild.WriteReleaseJson(release, Path.Combine(releaseDirectory, "release.json"));

        Directory.Delete(buildDirectory, recursive: true);

        Console.WriteLine($"launcher {version} ready: {releaseDirectory}");
        Console.WriteLine($"{ExeName}: {release.File.Size / (1024.0 * 1024):F1} MB");
    }
}
