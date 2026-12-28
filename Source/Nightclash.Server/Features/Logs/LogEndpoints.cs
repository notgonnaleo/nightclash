using System.Data.Common;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Dapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Nightclash.Server.Features.Players;
using Nightclash.Server.Services;
using Nightclash.Shared.Models;
using Npgsql;

namespace Nightclash.Server.Features.Logs;

/// <summary>
/// The players' log uploads (POST /v1/logs, CLOUD.md §3-4). The zip is checked while it is unpacked, packed again with only the files
/// that passed, under flat safe names, and kept on disk; the answer is the code that finds it. Nothing in it is opened or run here;
/// only an admin can download it again (LogListEndpoints).
/// </summary>
public static class LogEndpoints
{
    public static IEndpointRouteBuilder MapLogs(this IEndpointRouteBuilder app)
    {
        const long BodyMaxBytes = 8 * 1024 * 1024 + 16384; // the zip and the meta part

        app.MapPost("/v1/logs", PostLog)
            .RequireRateLimiting(RateLimits.LogUpload)
            .WithMetadata(new RequestSizeLimitAttribute(BodyMaxBytes));
        return app;
    }

    private static async Task<IResult> PostLog(HttpRequest request, NpgsqlDataSource db, IConfiguration config, IWebHostEnvironment env,
        IOptions<Microsoft.AspNetCore.Http.Json.JsonOptions> json, CancellationToken ct)
    {
        const long ZipMaxBytes = 8 * 1024 * 1024;
        const int MetaMaxLength = 4096;
        // An individual SteamID64: universe 1, type 1, instance 1, account id 1 .. 2^32-1.
        const long SteamId64Min = 76561197960265729;
        const long SteamId64Max = 76561202255233023;

        const string LogSql = """
            INSERT INTO log_files (player_id, file_name, file_path, size_bytes, created_at)
            VALUES (@PlayerId, @FileName, @FilePath, @SizeBytes, @CreatedAt)
            """;

        if (!request.HasFormContentType)
        {
            return Results.BadRequest(new { error = "not a multipart form" });
        }
        IFormCollection form = await request.ReadFormAsync(ct);

        string metaText = form["meta"].ToString();
        if (metaText.Length == 0 || metaText.Length > MetaMaxLength)
        {
            return Results.BadRequest(new { error = "bad meta" });
        }
        LogUploadMeta? meta;
        try
        {
            meta = JsonSerializer.Deserialize<LogUploadMeta>(metaText, json.Value.SerializerOptions);
        }
        catch (JsonException)
        {
            return Results.BadRequest(new { error = "bad meta" });
        }
        if (meta == null)
        {
            return Results.BadRequest(new { error = "bad meta" });
        }
        if (meta.SteamId < SteamId64Min || meta.SteamId > SteamId64Max)
        {
            return Results.BadRequest(new { error = "bad meta.steam_id" });
        }

        IFormFile? file = form.Files.GetFile("file");
        if (file == null || file.Length == 0 || file.Length > ZipMaxBytes)
        {
            return Results.BadRequest(new { error = "bad file" });
        }

        Guid code = Guid.NewGuid();
        string crashMark = meta.IsLauncherCrash ? "crash_" : "";
        string fileName = $"{meta.CreatedAt.UtcDateTime:yyyy-MM-dd_HH-mm}_{crashMark}{code}.zip";
        string filePath = $"logs/{meta.SteamId}/{fileName}"; // one folder per player
        string fullPath = Path.Combine(BlobStorage.GetDirectory(config, env), filePath);
        string partPath = fullPath + ".part";
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);

        string? bad;
        using (var upload = new MemoryStream((int)file.Length))
        {
            await file.CopyToAsync(upload, ct);
            upload.Position = 0;
            try
            {
                bad = await UpdatePackedZip(upload, partPath, ct);
            }
            catch
            {
                File.Delete(partPath);
                throw;
            }
        }
        if (bad != null)
        {
            File.Delete(partPath);
            return Results.BadRequest(new { error = bad });
        }
        File.Move(partPath, fullPath);

        try
        {
            await using NpgsqlConnection conn = await db.OpenConnectionAsync(ct);
            await using DbTransaction transaction = await conn.BeginTransactionAsync(ct);
            long playerId = await PlayerRepository.UpdatePlayer(conn, transaction, meta.SteamId, null, null, ct);
            var log = new
            {
                PlayerId = playerId,
                FileName = fileName,
                FilePath = filePath,
                SizeBytes = (int)new FileInfo(fullPath).Length,
                CreatedAt = meta.CreatedAt.ToUniversalTime(),
            };
            await conn.ExecuteAsync(new CommandDefinition(LogSql, log, transaction, cancellationToken: ct));
            await transaction.CommitAsync(ct);
        }
        catch
        {
            File.Delete(fullPath); // no row points at it
            throw;
        }

        return Results.Json(new LogUploadResponse { Code = code }, statusCode: StatusCodes.Status201Created);
    }

    /// <summary>
    /// Unpacks the upload and writes every accepted file into a new zip at `targetPath`, counting the bytes as they come (a zip bomb stops
    /// at the limit). Why the upload is refused, or null when the new zip is complete.
    /// </summary>
    private static async Task<string?> UpdatePackedZip(Stream upload, string targetPath, CancellationToken ct)
    {
        const int FilesMax = 30;
        const long UnpackedMaxBytes = 64L * 1024 * 1024;
        string[] keptAsIs = [".log", ".txt", ".toml", ".json", ".dmp"];

        ZipArchive source;
        try
        {
            source = new ZipArchive(upload, ZipArchiveMode.Read, leaveOpen: true);
        }
        catch (InvalidDataException)
        {
            return "not a zip";
        }

        using (source)
        {
            List<ZipArchiveEntry> files = [.. source.Entries.Where(entry => entry.Name.Length != 0)]; // a folder has no name
            if (files.Count == 0 || files.Count > FilesMax)
            {
                return $"bad file count (1 to {FilesMax})";
            }

            await using var target = new FileStream(targetPath, FileMode.CreateNew, FileAccess.Write);
            using var packed = new ZipArchive(target, ZipArchiveMode.Create);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            byte[] buffer = new byte[81920];
            long unpacked = 0;

            foreach (ZipArchiveEntry entry in files)
            {
                string name = GetSafeName(entry.Name);
                string extension = Path.GetExtension(name).ToLowerInvariant();
                bool image = extension is ".png" or ".jpg" or ".jpeg";
                if (!image && !keptAsIs.Contains(extension))
                {
                    return $"file kind not accepted: {name}";
                }
                name = GetUniqueName(name, names);

                Stream input;
                try
                {
                    input = entry.Open();
                }
                catch (InvalidDataException)
                {
                    return $"broken file in the zip: {name}";
                }

                await using (input)
                {
                    await using Stream output = packed.CreateEntry(name, CompressionLevel.Optimal).Open();
                    bool first = true;
                    int read;
                    while ((read = await input.ReadAsync(buffer, ct)) > 0)
                    {
                        if (first && image && !IsImage(buffer.AsSpan(0, read), extension))
                        {
                            return $"not a real image: {name}";
                        }
                        first = false;
                        unpacked += read;
                        if (unpacked > UnpackedMaxBytes)
                        {
                            return "more than 64 MB unpacked";
                        }
                        await output.WriteAsync(buffer.AsMemory(0, read), ct);
                    }
                    if (first && image)
                    {
                        return $"not a real image: {name}";
                    }
                }
            }
        }
        return null;
    }

    /// <summary>
    /// A flat file name: every character but A-Z, a-z, 0-9, '.', '_' and '-' becomes '_', so no path can come out of it.
    /// </summary>
    private static string GetSafeName(string name)
    {
        const int NameMaxLength = 100;

        var safe = new StringBuilder(Math.Min(name.Length, NameMaxLength));
        foreach (char letter in name.Length > NameMaxLength ? name[^NameMaxLength..] : name)
        {
            safe.Append(char.IsAsciiLetterOrDigit(letter) || letter is '.' or '_' or '-' ? letter : '_');
        }
        return safe.ToString();
    }

    /// <summary>
    /// The name, with "-2", "-3"... before the extension when the new zip already holds it.
    /// </summary>
    private static string GetUniqueName(string name, HashSet<string> names)
    {
        string unique = name;
        int number = 2;
        while (!names.Add(unique))
        {
            unique = $"{Path.GetFileNameWithoutExtension(name)}-{number}{Path.GetExtension(name)}";
            number++;
        }
        return unique;
    }

    /// <summary>
    /// The first bytes really start a PNG or a JPEG: the extension alone decides nothing.
    /// </summary>
    private static bool IsImage(ReadOnlySpan<byte> start, string extension)
    {
        ReadOnlySpan<byte> png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        ReadOnlySpan<byte> jpeg = [0xFF, 0xD8, 0xFF];

        return extension == ".png" ? start.StartsWith(png) : start.StartsWith(jpeg);
    }
}
