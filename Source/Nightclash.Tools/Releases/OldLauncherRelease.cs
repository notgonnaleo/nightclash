using System.IO.Compression;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Nightclash.Tools.Releases;

/// <summary>
/// The release that moves the players of the old launcher to the new one: that launcher replaces itself with the exe of the "Latest"
/// GitHub release when its version is higher. So v0.4.8 is the mod of v0.4.7 with the new launcher.
/// Migration strategy related, remove this when all players are off the old launcher.
/// </summary>
public static class OldLauncherRelease
{
    /// <summary>
    /// Makes v0.4.8 as a draft on GitHub, only while v0.4.7 is the "Latest" release. Publishing it by hand is what moves every player.
    /// </summary>
    public static void AddDraft(string repoRoot, string launcherPath)
    {
        const string OldVersion = "0.4.7";
        const string NewVersion = "0.4.8";
        const string ZipName = "Nightclash.zip";

        GitHubRelease? latest = GitHubClient.GetRelease(null);
        if (latest == null || latest.TagName != $"v{OldVersion}")
        {
            return;
        }
        if (GitHubClient.GetRelease($"v{NewVersion}") != null)
        {
            Console.WriteLine($"v{NewVersion} is already on GitHub");
            return;
        }

        string directory = Path.Combine(repoRoot, "Releases", "mod", NewVersion);
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }
        Directory.CreateDirectory(directory);
        GitHubClient.DownloadFiles($"v{OldVersion}", directory, [ZipName, "release.json"]);

        string zipPath = Path.Combine(directory, ZipName);
        string releaseJsonPath = Path.Combine(directory, "release.json");
        string newLauncherPath = Path.Combine(directory, Path.GetFileName(launcherPath));
        File.Copy(launcherPath, newLauncherPath);
        UpdateZipVersion(zipPath, OldVersion, NewVersion);

        // Everything else stays: it is what the old launcher reads, and ours does not write all of it.
        string notes = $"- New launcher: sign in with Steam the first time you open it\n- The mod is the same as v{OldVersion}";
        JsonNode release = JsonNode.Parse(File.ReadAllText(releaseJsonPath))!;
        release["version"] = NewVersion;
        release["tag"] = $"v{NewVersion}";
        release["published"] = DateTime.UtcNow.ToString("yyyy-MM-dd");
        release["notes"] = notes;
        UpdateFile(release["zip"]!, zipPath);
        UpdateFile(release["launcher"]!, newLauncherPath);
        JsonSerializerOptions options = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        File.WriteAllText(releaseJsonPath, release.ToJsonString(options));

        // On the same commit as v0.4.7: the mod inside was built from it.
        GitHubClient.AddRelease($"v{NewVersion}", $"Nightclash v{NewVersion}", notes, latest.TargetCommitish, "--draft",
            [zipPath, newLauncherPath, releaseJsonPath]);
        Console.WriteLine($"v{NewVersion} is a draft on GitHub: publish it there as the Latest release to move everyone off the old launcher");
    }

    /// <summary>
    /// Changes the version in the first line of the mod's VERSION.txt, inside the zip.
    /// </summary>
    private static void UpdateZipVersion(string zipPath, string oldVersion, string newVersion)
    {
        const string EntryName = "NightreignPvP/VERSION.txt";

        using ZipArchive zip = ZipFile.Open(zipPath, ZipArchiveMode.Update);
        ZipArchiveEntry? entry = zip.GetEntry(EntryName);
        if (entry == null)
        {
            throw new InvalidDataException($"the zip of v{oldVersion} has no {EntryName}");
        }
        string text;
        using (StreamReader reader = new(entry.Open()))
        {
            text = reader.ReadToEnd();
        }
        string oldLine = $"version {oldVersion}";
        if (!text.StartsWith(oldLine))
        {
            throw new InvalidDataException($"{EntryName} does not start with \"{oldLine}\"");
        }

        entry.Delete();
        using StreamWriter writer = new(zip.CreateEntry(EntryName).Open());
        writer.Write($"version {newVersion}{text[oldLine.Length..]}");
    }

    private static void UpdateFile(JsonNode file, string path)
    {
        file["sha256"] = ReleaseBuild.GetSha256(path);
        file["size"] = new FileInfo(path).Length;
    }
}
