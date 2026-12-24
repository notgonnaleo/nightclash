using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using Nightclash.Shared.Models;

namespace Nightclash.Tools.Releases;

/// <summary>
/// The steps that building the mod and building the launcher have in common.
/// </summary>
public static class ReleaseBuild
{
    public static void CheckVersion(string version)
    {
        const int MaxLength = 32; // what the server takes as a player's mod version

        // The same form the server asks for (ReleaseEndpoints).
        // A necessary evil, I hate you so fucking much this Regex looks like dogshit but I have too much other stuff to worry about right now. I WILL COME BACK..
        if (!Regex.IsMatch(version, @"^[0-9]+\.[0-9]+\.[0-9]+(-beta\.[0-9]+)?\z") || version.Length > MaxLength)
        {
            throw new ArgumentException($"bad version \"{version}\": use 0.5.0 for a stable or 0.5.0-beta.1 for a beta");
        }
    }

    public static ReleaseChannel GetChannel(string version)
    {
        return version.Contains("-beta.") ? ReleaseChannel.Beta : ReleaseChannel.Stable;
    }

    /// <summary>
    /// The version of the last beta or stable built on this PC.
    /// </summary>
    public static string GetLastBuilt(string releasesDirectory, ReleaseChannel channel, string buildCommand)
    {
        DirectoryInfo releases = new(releasesDirectory);
        FileInfo? newest = releases.Exists
            ? releases.GetDirectories()
                .Where(directory => GetChannel(directory.Name) == channel)
                .Select(directory => new FileInfo(Path.Combine(directory.FullName, "release.json")))
                .Where(file => file.Exists)
                .MaxBy(file => file.LastWriteTimeUtc)
            : null;
        if (newest == null)
        {
            string channelName = channel.ToString().ToLowerInvariant();
            throw new FileNotFoundException($"no {channelName} is built: run \"{buildCommand} --{channelName}\" first");
        }
        return newest.Directory!.Name;
    }

    /// <summary>
    /// The API's address, checked: a build that talks to localhost or to nothing must never reach a player.
    /// </summary>
    public static string GetApiUrl(string? apiUrl)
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
    /// Compiles a project in a folder of its own, so the F5 build in bin is left alone. Returns the folder with the result.
    /// </summary>
    public static string PublishProject(string projectPath, string version, string apiUrl, string buildDirectory, string[] extraArguments)
    {
        string publishDirectory = Path.Combine(buildDirectory, "publish");
        string[] arguments =
        [
            "publish", projectPath,
            "-c", "Release",
            "-o", publishDirectory,
            "--artifacts-path", Path.Combine(buildDirectory, "artifacts"),
            $"-p:Version={version}",
            $"-p:NightclashApiUrl={apiUrl}",
            .. extraArguments,
        ];

        using Process process = Process.Start(new ProcessStartInfo("dotnet", arguments) { UseShellExecute = false })!;
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"{Path.GetFileNameWithoutExtension(projectPath)} did not compile (exit {process.ExitCode})");
        }
        return publishDirectory;
    }

    /// <summary>
    /// The file as release.json describes it.
    /// </summary>
    public static ReleaseFile GetReleaseFile(string path)
    {
        return new ReleaseFile
        {
            Name = Path.GetFileName(path),
            Sha256 = GetSha256(path),
            Size = new FileInfo(path).Length,
        };
    }

    public static void WriteReleaseJson<T>(T release, string path) where T : Release
    {
        JsonSerializerOptions options = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };
        File.WriteAllText(path, JsonSerializer.Serialize(release, options));
    }

    public static string GetSha256(string path)
    {
        using FileStream file = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(file));
    }
}
