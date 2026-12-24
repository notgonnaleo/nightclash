using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace Nightclash.Tools.Releases;

/// <summary>
/// The releases of our GitHub repository, through the gh program and the account signed in to it.
/// </summary>
public static class GitHubClient
{
    // Every call names it, so the folder the command runs in does not matter.
    private const string Repository = "notgonnaleo/nightclash";

    /// <summary>
    /// The release with that tag, drafts too, or the "Latest" one when it is null. Null when there is none.
    /// </summary>
    public static GitHubRelease? GetRelease(string? tag)
    {
        const string NotFound = "release not found";

        List<string> arguments = ["release", "view", "--repo", Repository, "--json", "tagName,isDraft,targetCommitish,assets"];
        if (tag != null)
        {
            arguments.Add(tag);
        }
        using Process process = Run(arguments, out string output, out string error);
        if (process.ExitCode != 0 && error.Contains(NotFound))
        {
            return null;
        }
        CheckWorked(process, error);
        JsonSerializerOptions options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        return JsonSerializer.Deserialize<GitHubRelease>(output, options);
    }

    /// <summary>
    /// True when the commit was pushed.
    /// </summary>
    public static bool HasCommit(string commit)
    {
        using Process process = Run(["api", $"repos/{Repository}/commits/{commit}", "--silent"], out _, out _);
        return process.ExitCode == 0;
    }

    /// <summary>
    /// Downloads these files of a release into the folder.
    /// </summary>
    public static void DownloadFiles(string tag, string directory, string[] fileNames)
    {
        List<string> arguments = ["release", "download", tag, "--repo", Repository, "--dir", directory];
        foreach (string fileName in fileNames)
        {
            arguments.Add("--pattern");
            arguments.Add(fileName);
        }
        using Process process = Run(arguments, out _, out string error);
        CheckWorked(process, error);
    }

    /// <summary>
    /// Makes a release on that commit. Never the "Latest" one: `type` is "--prerelease" or "--draft".
    /// </summary>
    public static void AddRelease(string tag, string title, string notes, string commit, string type, string[] files)
    {
        using Process process = Run(
            ["release", "create", tag, .. files, "--repo", Repository, "--target", commit, "--title", title, "--notes", notes, type],
            out _, out string error);
        CheckWorked(process, error);
    }

    private static Process Run(List<string> arguments, out string output, out string error)
    {
        ProcessStartInfo start = new("gh", arguments)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        Process process = Process.Start(start)!;
        Task<string> errorText = process.StandardError.ReadToEndAsync();
        output = process.StandardOutput.ReadToEnd();
        error = errorText.Result;
        process.WaitForExit();
        return process;
    }

    private static void CheckWorked(Process process, string error)
    {
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"GitHub: {error.Trim()}");
        }
    }
}
