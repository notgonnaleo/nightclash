using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Nightclash;

internal sealed record ReleaseAsset(string Name, string Sha256, long Size);
internal sealed record ClientRelease(string Version, string RuntimeIdentifier, ReleaseAsset Asset);
internal sealed record ReleaseManifest(string Version, string Tag, string Published, string Notes, ReleaseAsset Zip, string GameVersion, string GameHash, string CoopVersion, string CoopHash, ClientRelease? Client, string Json);
internal sealed record CoopRelease(string Tag, string Name, long Size);

internal static class ReleaseInstaller
{
    private static readonly string CacheFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Nightclash", "last-release.json");

    public static ReleaseManifest ParseManifest(string text)
    {
        try { return ParseManifestCore(text); }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException or OverflowException)
        { throw new InvalidDataException("The release manifest is damaged.", ex); }
    }

    private static ReleaseManifest ParseManifestCore(string text)
    {
        using var doc = JsonDocument.Parse(text);
        var root = doc.RootElement;
        if (root.GetProperty("schema").GetInt32() != 1) throw new InvalidDataException("This release requires a newer launcher.");
        string version = root.GetProperty("version").GetString() ?? "";
        string tag = root.GetProperty("tag").GetString() ?? "";
        var zip = root.GetProperty("zip");
        string name = zip.GetProperty("name").GetString() ?? "";
        string hash = zip.GetProperty("sha256").GetString() ?? "";
        long size = zip.GetProperty("size").GetInt64();
        var game = root.GetProperty("game");
        var coop = root.GetProperty("seamless_coop");
        string gameVersion = game.GetProperty("version").GetString() ?? "";
        string gameHash = game.GetProperty("exe_sha256").GetString() ?? "";
        string coopVersion = coop.GetProperty("version").GetString() ?? "";
        string coopHash = coop.GetProperty("nrsc_sha256").GetString() ?? "";
        if (!SemanticVersion.TryParse(version, out _) || !SafeSegment(tag) || !SafeSegment(name) || !ValidHash(hash) || !ValidHash(gameHash) || !ValidHash(coopHash) || string.IsNullOrWhiteSpace(gameVersion) || string.IsNullOrWhiteSpace(coopVersion) || size <= 0)
            throw new InvalidDataException("The release manifest has invalid asset information.");
        ClientRelease? client = null;
        // The replacement publishing pipeline can advertise a self-contained C# executable
        // using client_launcher: { format, version, rid, name, sha256, size }.
        // Existing releases advertise a different launcher and are left untouched.
        if (root.TryGetProperty("client_launcher", out var clientJson) && clientJson.ValueKind == JsonValueKind.Object &&
            clientJson.TryGetProperty("format", out var format) && format.GetString() == "dotnet-single-file")
        {
            string clientVersion = clientJson.GetProperty("version").GetString() ?? "";
            string rid = clientJson.GetProperty("rid").GetString() ?? "";
            string clientName = clientJson.GetProperty("name").GetString() ?? "";
            string clientHash = clientJson.GetProperty("sha256").GetString() ?? "";
            long clientSize = clientJson.GetProperty("size").GetInt64();
            if (!SemanticVersion.TryParse(clientVersion, out _) || !SafeSegment(rid) || !SafeSegment(clientName) || !ValidHash(clientHash) || clientSize <= 0)
                throw new InvalidDataException("The launcher update information is invalid.");
            client = new ClientRelease(clientVersion, rid, new ReleaseAsset(clientName, clientHash, clientSize));
        }
        return new(version, tag, root.GetProperty("published").GetString() ?? "", root.TryGetProperty("notes", out var notes) ? notes.GetString() ?? "" : "", new(name, hash, size), gameVersion, gameHash, coopVersion, coopHash, client, text);
    }

    private static bool ValidHash(string hash) => hash.Length == 64 && hash.All(Uri.IsHexDigit);
    private static bool SafeSegment(string value) => value.Length > 0 && value != "." && value != ".." && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-');

    public static async Task<ReleaseManifest> LatestAsync()
    {
        string? local = Environment.GetEnvironmentVariable("NRPVP_RELEASE_DIR");
        if (!string.IsNullOrWhiteSpace(local)) return ParseManifest(await File.ReadAllTextAsync(Path.Combine(local, "release.json")));
        string text;
        try
        {
            using var client = MakeClient(TimeSpan.FromSeconds(10));
            text = await GetTextAsync(client, GithubUrl(null, "release.json"));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
        {
            try
            {
                using var cached = JsonDocument.Parse(await File.ReadAllTextAsync(CacheFile));
                var timestamp = cached.RootElement.GetProperty("checked").GetDateTimeOffset();
                if (timestamp > DateTimeOffset.UtcNow || DateTimeOffset.UtcNow - timestamp > TimeSpan.FromHours(24)) throw new InvalidDataException("Cached release information has expired.");
                return ParseManifest(cached.RootElement.GetProperty("manifest").GetString()!);
            }
            catch (Exception cacheError) when (cacheError is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException or InvalidDataException or FormatException or InvalidOperationException or ArgumentNullException)
            { throw new IOException("Could not check the latest release. Check your connection and try again.", ex); }
        }
        var manifest = ParseManifest(text);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(CacheFile)!);
            await File.WriteAllTextAsync(CacheFile, JsonSerializer.Serialize(new { @checked = DateTimeOffset.UtcNow, manifest = text }));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return manifest;
    }

    private static HttpClient MakeClient(TimeSpan? timeout)
    {
        var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
        client.Timeout = timeout ?? Timeout.InfiniteTimeSpan;
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Nightclash-Launcher/1.0");
        return client;
    }

    private static Uri GithubUrl(string? tag, string name)
    {
        string repo = Environment.GetEnvironmentVariable("NRPVP_RELEASES_REPO") ?? "notgonnaleo/nightclash";
        string[] parts = repo.Split('/');
        if (parts.Length != 2 || parts.Any(part => !SafeSegment(part)) || !SafeSegment(name) || (tag is not null && !SafeSegment(tag)))
            throw new InvalidDataException("Invalid release source.");
        string where = tag is null ? "latest/download" : "download/" + Uri.EscapeDataString(tag);
        return new Uri($"https://github.com/{parts[0]}/{parts[1]}/releases/{where}/{Uri.EscapeDataString(name)}");
    }

    private static async Task<HttpResponseMessage> GetAsync(HttpClient client, Uri uri)
    {
        for (int redirects = 0; redirects <= 10; redirects++)
        {
            string host = uri.Host;
            if (uri.Scheme != Uri.UriSchemeHttps || !(host.Equals("github.com", StringComparison.OrdinalIgnoreCase) || host.EndsWith(".github.com", StringComparison.OrdinalIgnoreCase) || host.EndsWith(".githubusercontent.com", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("The release download redirected to an unexpected host.");
            var response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead);
            if ((int)response.StatusCode is >= 300 and < 400 && response.Headers.Location is { } location)
            {
                uri = location.IsAbsoluteUri ? location : new Uri(uri, location);
                response.Dispose();
                continue;
            }
            if (!response.IsSuccessStatusCode)
            {
                var status = response.StatusCode;
                response.Dispose();
                throw new HttpRequestException($"Release server returned HTTP {(int)status}.", null, status);
            }
            return response;
        }
        throw new HttpRequestException("Too many release redirects.");
    }

    private static async Task<string> GetTextAsync(HttpClient client, Uri uri)
    {
        using var response = await GetAsync(client, uri);
        return await response.Content.ReadAsStringAsync();
    }

    public static async Task<CoopRelease?> LatestCoopReleaseAsync()
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Nightclash-Launcher/1.0");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        using var response = await client.GetAsync("https://api.github.com/repos/yuiamoroll/NightreignSeamlessCoopRelease/releases/latest");
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        string tag = doc.RootElement.GetProperty("tag_name").GetString() ?? "";
        if (!SafeSegment(tag)) throw new InvalidDataException("The Seamless Co-op release tag is invalid.");
        foreach (var asset in doc.RootElement.GetProperty("assets").EnumerateArray())
        {
            string name = asset.GetProperty("name").GetString() ?? "";
            long size = asset.GetProperty("size").GetInt64();
            if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) && SafeSegment(name) && size > 0)
                return new CoopRelease(tag, name, size);
        }
        return null;
    }

    public static async Task DownloadCoopAsync(CoopRelease release, string destination)
    {
        if (!SafeSegment(release.Tag) || !SafeSegment(release.Name) || release.Size <= 0) throw new InvalidDataException("The Seamless Co-op release is invalid.");
        var uri = new Uri("https://github.com/yuiamoroll/NightreignSeamlessCoopRelease/releases/download/" + Uri.EscapeDataString(release.Tag) + "/" + Uri.EscapeDataString(release.Name));
        using var client = MakeClient(null);
        using var response = await GetAsync(client, uri);
        await using var input = await response.Content.ReadAsStreamAsync();
        await using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
        byte[] buffer = new byte[81920]; long total = 0; int read;
        while ((read = await input.ReadAsync(buffer)) > 0)
        {
            total += read;
            if (total > release.Size) throw new InvalidDataException("The Seamless Co-op download exceeds its declared size.");
            await output.WriteAsync(buffer.AsMemory(0, read));
        }
        if (total != release.Size) throw new InvalidDataException("The Seamless Co-op download is incomplete.");
    }

    public static Task DownloadAsync(ReleaseManifest manifest, string destination, IProgress<double>? progress = null) => DownloadAssetAsync(manifest, manifest.Zip, destination, progress);

    public static async Task DownloadAssetAsync(ReleaseManifest manifest, ReleaseAsset asset, string destination, IProgress<double>? progress = null)
    {
        string? local = Environment.GetEnvironmentVariable("NRPVP_RELEASE_DIR");
        using var client = MakeClient(null);
        using var response = string.IsNullOrWhiteSpace(local) ? await GetAsync(client, GithubUrl(manifest.Tag, asset.Name)) : null;
        await using var input = response is null ? File.OpenRead(Path.Combine(local!, asset.Name)) : await response.Content.ReadAsStreamAsync();
        await using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[81920]; long total = 0; int read;
        while ((read = await input.ReadAsync(buffer)) > 0)
        {
            total += read;
            if (total > asset.Size) throw new InvalidDataException("The release download exceeds its declared size.");
            hash.AppendData(buffer, 0, read);
            await output.WriteAsync(buffer.AsMemory(0, read));
            progress?.Report((double)total / asset.Size);
        }
        if (total != asset.Size || !Convert.ToHexString(hash.GetHashAndReset()).Equals(asset.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The release download failed its checksum or size check.");
    }

    public static void Install(string game, string zipPath, ReleaseManifest manifest)
    {
        if (LauncherService.NormalizeGameFolder(game) is null) throw new InvalidOperationException("Choose a valid game folder first.");
        using var installLock = AcquireInstallLock(game);
        if (System.Diagnostics.Process.GetProcessesByName("nightreign").Length > 0) throw new InvalidOperationException("Close the game before installing Nightclash.");
        string stage = Path.Combine(game, ".nightclash-stage-" + Guid.NewGuid().ToString("N"));
        string mod = Path.Combine(game, "NightreignPvP");
        string backup = Path.Combine(game, ".nightclash-backup-" + Guid.NewGuid().ToString("N"));
        bool movedOld = false, committed = false;
        try
        {
            Directory.CreateDirectory(stage);
            if (Directory.Exists(mod)) CopyDirectory(mod, stage);
            foreach (string dir in new[] { "gamedata", "me3" })
            {
                string old = Path.Combine(stage, dir);
                if (Directory.Exists(old)) Directory.Delete(old, true);
            }
            string config = Path.Combine(stage, "nrpvp.toml");
            string room = File.Exists(config) ? PrivateRoom.Read(File.ReadAllText(config)) : "";
            if (File.Exists(config)) File.Copy(config, Path.Combine(stage, "nrpvp.toml.bak"), true);
            using var archive = ZipFile.OpenRead(zipPath);
            bool foundDll = false;
            foreach (var entry in archive.Entries)
            {
                string name = entry.FullName.Replace('\\', '/');
                if (!name.StartsWith("NightreignPvP/", StringComparison.OrdinalIgnoreCase) || name.EndsWith('/')) continue;
                string relative = name["NightreignPvP/".Length..];
                string[] segments = relative.Split('/');
                if (segments.Any(part => part.Length == 0 || part is "." or ".." || part.Contains(':')) || ((entry.ExternalAttributes >> 16) & 0xF000) == 0xA000)
                    throw new InvalidDataException("The release archive contains an unsafe path.");
                string target = Path.Combine(stage, Path.Combine(segments));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                entry.ExtractToFile(target, true);
                foundDll |= relative.Equals("nrpvp.dll", StringComparison.OrdinalIgnoreCase);
            }
            if (!foundDll || !File.Exists(Path.Combine(stage, "me3", "me3.exe")) || !File.Exists(Path.Combine(stage, "gamedata", "event", "m10_00_00_00.emevd.dcx")) || !File.Exists(Path.Combine(stage, "gamedata", "map", "mapstudio", "m60_00_00_99.msb.dcx")))
                throw new InvalidDataException("The release archive is missing required Nightclash files.");
            if (room.Length > 0 && File.Exists(config)) File.WriteAllText(config, PrivateRoom.Write(File.ReadAllText(config), room));
            File.WriteAllText(Path.Combine(stage, "release.json"), manifest.Json);
            if (System.Diagnostics.Process.GetProcessesByName("nightreign").Length > 0) throw new InvalidOperationException("The game started during installation. Close it and try again.");
            if (Directory.Exists(mod)) { Directory.Move(mod, backup); movedOld = true; }
            Directory.Move(stage, mod); committed = true;
        }
        catch
        {
            if (movedOld && !committed && !Directory.Exists(mod)) Directory.Move(backup, mod);
            throw;
        }
        finally
        {
            if (Directory.Exists(stage)) Directory.Delete(stage, true);
            if (committed && Directory.Exists(backup)) Directory.Delete(backup, true);
        }
    }

    public static void InstallSeamlessCoop(string game, string zipPath)
    {
        if (LauncherService.NormalizeGameFolder(game) is null) throw new InvalidOperationException("Choose a valid game folder first.");
        using var installLock = AcquireInstallLock(game);
        if (System.Diagnostics.Process.GetProcessesByName("nightreign").Length > 0) throw new InvalidOperationException("Close the game before installing Seamless Co-op.");
        string work = Path.Combine(game, ".nightclash-coop-" + Guid.NewGuid().ToString("N"));
        string staged = Path.Combine(work, "staged");
        string backup = Path.Combine(work, "backup");
        var changed = new List<(string Target, string? Backup)>();
        bool preserveBackup = false;
        try
        {
            Directory.CreateDirectory(staged);
            using var archive = ZipFile.OpenRead(zipPath);
            var entries = archive.Entries.Select(entry => (Entry: entry, Name: entry.FullName.Replace('\\', '/'))).ToArray();
            const string dll = "SeamlessCoop/nrsc.dll";
            var match = entries.FirstOrDefault(entry => entry.Name.EndsWith(dll, StringComparison.OrdinalIgnoreCase) && (entry.Name.Length == dll.Length || entry.Name[^(dll.Length + 1)] == '/'));
            if (match.Entry is null) throw new InvalidDataException("This archive does not contain Seamless Co-op for Nightreign.");
            string prefix = match.Name[..^dll.Length];
            foreach (var (entry, name) in entries)
            {
                if (!name.StartsWith(prefix, StringComparison.Ordinal) || name.EndsWith('/')) continue;
                string relative = name[prefix.Length..];
                string[] segments = relative.Split('/');
                if (segments.Any(part => part.Length == 0 || part is "." or ".." || part.Contains(':')) || ((entry.ExternalAttributes >> 16) & 0xF000) == 0xA000)
                    throw new InvalidDataException("The archive contains an unsafe path.");
                if (relative.Equals("SeamlessCoop/nrsc_settings.ini", StringComparison.OrdinalIgnoreCase) && File.Exists(Path.Combine(game, "SeamlessCoop", "nrsc_settings.ini"))) continue;
                string target = Path.Combine(staged, Path.Combine(segments));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                entry.ExtractToFile(target, true);
            }
            foreach (string file in Directory.EnumerateFiles(staged, "*", SearchOption.AllDirectories))
            {
                if (System.Diagnostics.Process.GetProcessesByName("nightreign").Length > 0) throw new InvalidOperationException("The game started during installation. Close it and try again.");
                string relative = Path.GetRelativePath(staged, file);
                string target = Path.Combine(game, relative);
                string? parent = Path.GetDirectoryName(target);
                while (parent is not null && !parent.Equals(game, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                {
                    if (Directory.Exists(parent) && (File.GetAttributes(parent) & FileAttributes.ReparsePoint) != 0)
                        throw new IOException("The installation path contains a linked directory.");
                    parent = Path.GetDirectoryName(parent);
                }
                if (File.Exists(target) && (File.GetAttributes(target) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("The installation path contains a linked file.");
                string? saved = null;
                if (File.Exists(target))
                {
                    saved = Path.Combine(backup, relative);
                    Directory.CreateDirectory(Path.GetDirectoryName(saved)!);
                    File.Copy(target, saved);
                }
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                changed.Add((target, saved));
                File.Copy(file, target, true);
            }
        }
        catch (Exception original)
        {
            try
            {
                foreach (var (target, saved) in changed.AsEnumerable().Reverse())
                {
                    if (saved is null) File.Delete(target);
                    else File.Copy(saved, target, true);
                }
            }
            catch (Exception rollback) when (rollback is IOException or UnauthorizedAccessException)
            {
                preserveBackup = true;
                throw new IOException($"Installation failed and rollback was incomplete. Backups are in {backup}.", new AggregateException(original, rollback));
            }
            throw;
        }
        finally { if (!preserveBackup && Directory.Exists(work)) Directory.Delete(work, true); }
    }

    internal static IDisposable AcquireInstallLock(string game)
    {
        string fullPath = Path.GetFullPath(game).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (OperatingSystem.IsWindows()) fullPath = fullPath.ToUpperInvariant();
        string digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(fullPath)));
        var mutex = new Mutex(false, "Nightclash-install-" + digest);
        bool acquired;
        try { acquired = mutex.WaitOne(0); }
        catch (AbandonedMutexException) { acquired = true; }
        if (!acquired) { mutex.Dispose(); throw new InvalidOperationException("Another Nightclash installation is already running for this game folder."); }
        return new InstallLock(mutex);
    }

    private sealed class InstallLock(Mutex mutex) : IDisposable
    {
        public void Dispose() { mutex.ReleaseMutex(); mutex.Dispose(); }
    }

    public static string? FindSeamlessCoopArchive(string downloads)
    {
        if (!Directory.Exists(downloads)) return null;
        try
        {
            foreach (var file in new DirectoryInfo(downloads).EnumerateFiles("*.zip").OrderByDescending(item => item.LastWriteTimeUtc).Take(40))
            {
                try
                {
                    using var archive = ZipFile.OpenRead(file.FullName);
                    if (archive.Entries.Any(entry =>
                    {
                        string name = entry.FullName.Replace('\\', '/');
                        const string suffix = "SeamlessCoop/nrsc.dll";
                        return name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) && (name.Length == suffix.Length || name[^(suffix.Length + 1)] == '/');
                    })) return file.FullName;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException) { }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return null;
    }

    private static void CopyDirectory(string source, string destination)
    {
        if ((File.GetAttributes(source) & FileAttributes.ReparsePoint) != 0) throw new IOException("The existing mod folder contains a linked directory.");
        Directory.CreateDirectory(destination);
        foreach (string file in Directory.EnumerateFiles(source))
        {
            if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0) throw new IOException("The existing mod folder contains a linked file.");
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), true);
        }
        foreach (string directory in Directory.EnumerateDirectories(source))
            CopyDirectory(directory, Path.Combine(destination, Path.GetFileName(directory)));
    }
}
