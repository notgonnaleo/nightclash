using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Nightclash.Server.Features.Auth;
using Nightclash.Server.Services;
using Nightclash.Shared.Models;
using Npgsql;

namespace Nightclash.Server.Features.Releases;

/// <summary>
/// The versions of the mod and of the launcher (CLOUD.md §4): the launcher reads them and downloads the beta, Leonardo publishes them. A stable zip is on
/// GitHub and we only point at it; a beta zip is on our disk and only leaves it for a player with access.
/// </summary>
public static class ReleaseEndpoints
{
    // More than one type of upload uses these.
    private const string ZipName = "Nightclash.zip";
    private const string ExeName = "Nightclash-Launcher.exe";
    private const int VersionMaxLength = 32;
    private const string DownloadUrl = "https://github.com/notgonnaleo/nightclash/releases/download";

    public static IEndpointRouteBuilder MapReleases(this IEndpointRouteBuilder app)
    {
        const long StableMaxBytes = 64 * 1024;
        const long BetaMaxBytes = 100 * 1024 * 1024;

        app.MapGet("/v1/releases", GetReleases).RequireRateLimiting(RateLimits.PerIp);
        app.MapGet("/v1/releases/newest", GetNewestReleases).RequireRateLimiting(RateLimits.BetaUpload);
        app.MapGet("/v1/launcher/releases/newest", GetNewestLauncherReleases).RequireRateLimiting(RateLimits.BetaUpload);
        app.MapGet("/v1/releases/{version}/file", GetReleaseFile).RequireRateLimiting(RateLimits.PerIp);
        app.MapGet("/v1/launcher/releases", GetLauncherReleases).RequireRateLimiting(RateLimits.PerIp);
        app.MapGet("/v1/launcher/releases/{version}/file", GetLauncherReleaseFile).RequireRateLimiting(RateLimits.PerIp);
        app.MapPost("/v1/releases", PostRelease)
            .RequireRateLimiting(RateLimits.PerIp)
            .WithMetadata(new RequestSizeLimitAttribute(StableMaxBytes));
        app.MapPost("/v1/releases/beta", PostBetaRelease)
            .RequireRateLimiting(RateLimits.BetaUpload)
            .WithMetadata(new RequestSizeLimitAttribute(BetaMaxBytes));
        app.MapPost("/v1/launcher/releases", PostLauncherRelease)
            .RequireRateLimiting(RateLimits.BetaUpload)
            .WithMetadata(new RequestSizeLimitAttribute(StableMaxBytes));
        app.MapPost("/v1/launcher/releases/beta", PostLauncherBetaRelease)
            .RequireRateLimiting(RateLimits.BetaUpload)
            .WithMetadata(new RequestSizeLimitAttribute(BetaMaxBytes));
        return app;
    }

    /// <summary>
    /// The newest stable, and the newest beta when the player has access.
    /// </summary>
    private static async Task<List<ModRelease>> GetReleases(HttpRequest request, NpgsqlDataSource db, CancellationToken ct)
    {
        await using NpgsqlConnection conn = await db.OpenConnectionAsync(ct);
        bool hasBetaAccess = await HasBetaAccess(request, conn, ct);
        List<ReleaseData> releases = await ReleaseRepository.GetNewestReleases(conn, ProductType.Mod, hasBetaAccess, ct);
        return releases.Select(GetModRelease).ToList();
    }

    /// <summary>
    /// The newest stable of the launcher, and its newest beta when the player has access.
    /// </summary>
    private static async Task<List<LauncherRelease>> GetLauncherReleases(HttpRequest request, NpgsqlDataSource db, CancellationToken ct)
    {
        await using NpgsqlConnection conn = await db.OpenConnectionAsync(ct);
        bool hasBetaAccess = await HasBetaAccess(request, conn, ct);
        List<ReleaseData> releases = await ReleaseRepository.GetNewestReleases(conn, ProductType.Launcher, hasBetaAccess, ct);
        return releases.Select(GetLauncherRelease).ToList();
    }

    /// <summary>
    /// The newest stable and the newest beta, for Nightclash.Tools to number the next one. Only for the admin.
    /// </summary>
    private static async Task<IResult> GetNewestReleases(HttpRequest request, NpgsqlDataSource db, IConfiguration config, CancellationToken ct)
    {
        if (!AdminAuth.IsAdmin(request, config))
        {
            return Results.Unauthorized();
        }
        await using NpgsqlConnection conn = await db.OpenConnectionAsync(ct);
        List<ReleaseData> releases = await ReleaseRepository.GetNewestReleases(conn, ProductType.Mod, true, ct);
        return Results.Ok(releases.Select(GetModRelease));
    }

    /// <summary>
    /// The newest stable and the newest beta of the launcher, for Nightclash.Tools to number the next one. Only for the admin.
    /// </summary>
    private static async Task<IResult> GetNewestLauncherReleases(HttpRequest request, NpgsqlDataSource db, IConfiguration config,
        CancellationToken ct)
    {
        if (!AdminAuth.IsAdmin(request, config))
        {
            return Results.Unauthorized();
        }
        await using NpgsqlConnection conn = await db.OpenConnectionAsync(ct);
        List<ReleaseData> releases = await ReleaseRepository.GetNewestReleases(conn, ProductType.Launcher, true, ct);
        return Results.Ok(releases.Select(GetLauncherRelease));
    }

    /// <summary>
    /// The zip of a beta of the mod.
    /// </summary>
    private static Task<IResult> GetReleaseFile(string version, HttpRequest request, NpgsqlDataSource db, IConfiguration config,
        IWebHostEnvironment env, CancellationToken ct)
    {
        return GetBetaFile(ProductType.Mod, version, "application/zip", request, db, config, env, ct);
    }

    /// <summary>
    /// The exe of a beta of the launcher.
    /// </summary>
    private static Task<IResult> GetLauncherReleaseFile(string version, HttpRequest request, NpgsqlDataSource db, IConfiguration config,
        IWebHostEnvironment env, CancellationToken ct)
    {
        return GetBetaFile(ProductType.Launcher, version, "application/octet-stream", request, db, config, env, ct);
    }

    /// <summary>
    /// The file of a beta. A player without access gets the same answer as for a version that does not exist.
    /// </summary>
    private static async Task<IResult> GetBetaFile(ProductType productType, string version, string contentType, HttpRequest request,
        NpgsqlDataSource db, IConfiguration config, IWebHostEnvironment env, CancellationToken ct)
    {
        ReleaseData? release;
        await using (NpgsqlConnection conn = await db.OpenConnectionAsync(ct))
        {
            release = await HasBetaAccess(request, conn, ct) ? await ReleaseRepository.GetRelease(conn, productType, version, ct) : null;
        }
        if (release == null || release.FilePath == null)
        {
            return Results.NotFound();
        }

        string fullPath = Path.Combine(BlobStorage.GetDirectory(config, env), release.FilePath);
        if (!File.Exists(fullPath))
        {
            return Results.NotFound();
        }
        return Results.File(fullPath, contentType, release.FileName);
    }

    /// <summary>
    /// Uploads a beta of the mod: `meta` is its release.json, `file` is its zip. Only for the admin.
    /// </summary>
    private static Task<IResult> PostBetaRelease(HttpRequest request, NpgsqlDataSource db, IConfiguration config, IWebHostEnvironment env,
        IOptions<Microsoft.AspNetCore.Http.Json.JsonOptions> json, CancellationToken ct)
    {
        return PostBeta<ModRelease>(request, db, config, env, json.Value.SerializerOptions,
            meta => GetReleaseData(meta, $"releases/mod/{meta.Version}.zip", null), GetModRelease, ct);
    }

    /// <summary>
    /// Uploads a beta of the launcher: `meta` is its release.json, `file` is its exe. Only for the admin.
    /// </summary>
    private static Task<IResult> PostLauncherBetaRelease(HttpRequest request, NpgsqlDataSource db, IConfiguration config,
        IWebHostEnvironment env, IOptions<Microsoft.AspNetCore.Http.Json.JsonOptions> json, CancellationToken ct)
    {
        return PostBeta<LauncherRelease>(request, db, config, env, json.Value.SerializerOptions,
            meta => GetLauncherReleaseData(meta, $"releases/launcher/{meta.Version}.exe", null), GetLauncherRelease, ct);
    }

    /// <summary>
    /// Checks the upload of a beta, keeps its file and adds its row. `getRow` makes the row from the release.json, only after the version
    /// is checked: the version is part of the file's path. `getAnswer` makes what the admin gets back.
    /// </summary>
    private static async Task<IResult> PostBeta<T>(HttpRequest request, NpgsqlDataSource db, IConfiguration config, IWebHostEnvironment env,
        JsonSerializerOptions json, Func<T, ReleaseData> getRow, Func<ReleaseData, object> getAnswer, CancellationToken ct) where T : Release
    {
        if (!AdminAuth.IsAdmin(request, config))
        {
            return Results.Unauthorized();
        }
        if (!request.HasFormContentType)
        {
            return Results.BadRequest(new { error = "not a multipart form" });
        }
        IFormCollection form = await request.ReadFormAsync(ct);
        T? meta = GetMeta<T>(form, json);
        if (meta == null)
        {
            return Results.BadRequest(new { error = "bad meta: it is not a release.json" });
        }
        if (meta.Channel != ReleaseChannel.Beta || meta.Version.Length > VersionMaxLength
            || !Regex.IsMatch(meta.Version, @"^[0-9]+\.[0-9]+\.[0-9]+-beta\.[0-9]+\z"))
        {
            return Results.BadRequest(new { error = "not a beta: the channel must be beta and the version such as 0.5.0-beta.1" });
        }
        IFormFile? file = form.Files.GetFile("file");
        if (file == null)
        {
            return Results.BadRequest(new { error = "a beta needs its file" });
        }
        ReleaseData release = getRow(meta);
        if (!await IsFileOfRelease(file, release, ct))
        {
            return Results.BadRequest(new { error = "the file is not the one in meta (size or sha256)" });
        }

        await using NpgsqlConnection conn = await db.OpenConnectionAsync(ct);
        await using DbTransaction transaction = await conn.BeginTransactionAsync(ct);
        if (!await ReleaseRepository.AddRelease(conn, transaction, release, ct))
        {
            return Results.Conflict(new { error = $"{meta.Version} is already published" });
        }
        List<string> oldPaths = await ReleaseRepository.UpdateOldBetas(conn, transaction, release.ProductType, ct);

        // The file goes before the commit: a row on the launchers' list always has its file.
        string directory = BlobStorage.GetDirectory(config, env);
        string fullPath = Path.Combine(directory, release.FilePath!);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        await using (FileStream target = File.Create(fullPath))
        {
            await file.CopyToAsync(target, ct);
        }
        await transaction.CommitAsync(ct);

        foreach (string oldPath in oldPaths)
        {
            string oldFile = Path.Combine(directory, oldPath);
            if (File.Exists(oldFile))
            {
                File.Delete(oldFile);
            }
        }
        return Results.Json(getAnswer(release), statusCode: StatusCodes.Status201Created);
    }

    /// <summary>
    /// Publishes a stable of the mod: `meta` is its release.json.
    /// </summary>
    private static async Task<IResult> PostRelease(HttpRequest request, NpgsqlDataSource db, IConfiguration config,
        IOptions<Microsoft.AspNetCore.Http.Json.JsonOptions> json, CancellationToken ct)
    {
        if (!HasPublishKey(request, config))
        {
            return Results.Unauthorized();
        }
        return await PostStable<ModRelease>(request, db, json.Value.SerializerOptions,
            meta => GetReleaseData(meta, null, $"{DownloadUrl}/v{meta.Version}/{ZipName}"), GetModRelease, ct);
    }

    /// <summary>
    /// Publishes a stable of the launcher: `meta` is its release.json. Only for the admin.
    /// </summary>
    private static async Task<IResult> PostLauncherRelease(HttpRequest request, NpgsqlDataSource db, IConfiguration config,
        IOptions<Microsoft.AspNetCore.Http.Json.JsonOptions> json, CancellationToken ct)
    {
        if (!AdminAuth.IsAdmin(request, config))
        {
            return Results.Unauthorized();
        }
        return await PostStable<LauncherRelease>(request, db, json.Value.SerializerOptions,
            meta => GetLauncherReleaseData(meta, null, $"{DownloadUrl}/launcher-v{meta.Version}/{ExeName}"), GetLauncherRelease, ct);
    }

    /// <summary>
    /// Checks a stable and adds its row. It has no file here: the file is the one on our GitHub release of that version. `getRow` builds
    /// the link, never taken from the request, only after the version is checked. `getAnswer` makes what the sender gets back.
    /// </summary>
    private static async Task<IResult> PostStable<T>(HttpRequest request, NpgsqlDataSource db, JsonSerializerOptions json,
        Func<T, ReleaseData> getRow, Func<ReleaseData, object> getAnswer, CancellationToken ct) where T : Release
    {
        if (!request.HasFormContentType)
        {
            return Results.BadRequest(new { error = "not a multipart form" });
        }
        T? meta = GetMeta<T>(await request.ReadFormAsync(ct), json);
        if (meta == null)
        {
            return Results.BadRequest(new { error = "bad meta: it is not a release.json" });
        }
        if (meta.Channel != ReleaseChannel.Stable || meta.Version.Length > VersionMaxLength
            || !Regex.IsMatch(meta.Version, @"^[0-9]+\.[0-9]+\.[0-9]+\z"))
        {
            return Results.BadRequest(new { error = "not a stable: the channel must be stable and the version such as 0.5.0" });
        }

        // Only we can put a file on our own releases, and the version is already checked: no request can point players anywhere else.
        ReleaseData release = getRow(meta);
        await using NpgsqlConnection conn = await db.OpenConnectionAsync(ct);
        await using DbTransaction transaction = await conn.BeginTransactionAsync(ct);
        if (!await ReleaseRepository.AddRelease(conn, transaction, release, ct))
        {
            return Results.Conflict(new { error = $"{meta.Version} is already published" });
        }
        await transaction.CommitAsync(ct);
        return Results.Json(getAnswer(release), statusCode: StatusCodes.Status201Created);
    }

    /// <summary>
    /// The release.json of the form, or null when it cannot be read.
    /// </summary>
    private static T? GetMeta<T>(IFormCollection form, JsonSerializerOptions options) where T : Release
    {
        try
        {
            return JsonSerializer.Deserialize<T>(form["meta"].ToString(), options);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// True when the file is the one the release.json describes.
    /// </summary>
    private static async Task<bool> IsFileOfRelease(IFormFile file, ReleaseData release, CancellationToken ct)
    {
        await using Stream content = file.OpenReadStream();
        string sha256 = Convert.ToHexString(await SHA256.HashDataAsync(content, ct));
        return file.Length == release.SizeBytes && sha256.Equals(release.Sha256, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The row of a release of the mod. A beta has the path of its zip, a stable has the link.
    /// </summary>
    private static ReleaseData GetReleaseData(ModRelease meta, string? filePath, string? url)
    {
        return new ReleaseData
        {
            ProductType = ProductType.Mod,
            Version = meta.Version,
            Channel = meta.Channel,
            Published = meta.Published.ToDateTime(TimeOnly.MinValue),
            Notes = meta.Notes,
            FileName = ZipName,
            FilePath = filePath,
            Url = url,
            Sha256 = meta.Zip.Sha256,
            SizeBytes = meta.Zip.Size,
            SeamlessCoopVersion = meta.SeamlessCoop.Version,
            SeamlessCoopSha256 = meta.SeamlessCoop.NrscSha256,
        };
    }

    /// <summary>
    /// The row of a release of the mod, as the launcher reads it. The mod always has its Seamless Co-op. A zip we keep is downloaded
    /// from our own route.
    /// </summary>
    private static ModRelease GetModRelease(ReleaseData release)
    {
        return new ModRelease
        {
            Version = release.Version,
            Channel = release.Channel,
            Published = DateOnly.FromDateTime(release.Published),
            Notes = release.Notes,
            Zip = new ReleaseFile
            {
                Name = release.FileName,
                Sha256 = release.Sha256,
                Size = release.SizeBytes,
                Url = release.Url ?? $"/v1/releases/{release.Version}/file",
            },
            SeamlessCoop = new ReleaseSeamlessCoop
            {
                Version = release.SeamlessCoopVersion!,
                NrscSha256 = release.SeamlessCoopSha256!,
            },
        };
    }

    /// <summary>
    /// The row of a release of the launcher. A beta has the path of its exe, a stable has the link.
    /// </summary>
    private static ReleaseData GetLauncherReleaseData(LauncherRelease meta, string? filePath, string? url)
    {
        return new ReleaseData
        {
            ProductType = ProductType.Launcher,
            Version = meta.Version,
            Channel = meta.Channel,
            Published = meta.Published.ToDateTime(TimeOnly.MinValue),
            Notes = meta.Notes,
            FileName = ExeName,
            FilePath = filePath,
            Url = url,
            Sha256 = meta.File.Sha256,
            SizeBytes = meta.File.Size,
        };
    }

    /// <summary>
    /// The row of a release of the launcher, in the shape of its release.json. An exe we keep is downloaded from our own route.
    /// </summary>
    private static LauncherRelease GetLauncherRelease(ReleaseData release)
    {
        return new LauncherRelease
        {
            Version = release.Version,
            Channel = release.Channel,
            Published = DateOnly.FromDateTime(release.Published),
            Notes = release.Notes,
            File = new ReleaseFile
            {
                Name = release.FileName,
                Sha256 = release.Sha256,
                Size = release.SizeBytes,
                Url = release.Url ?? $"/v1/launcher/releases/{release.Version}/file",
            },
        };
    }

    /// <summary>
    /// True when the request comes from a signed-in player who may have the beta.
    /// </summary>
    private static async Task<bool> HasBetaAccess(HttpRequest request, NpgsqlConnection conn, CancellationToken ct)
    {
        PlayerAccount? player = await SessionRepository.GetPlayer(conn, request, ct);
        return player != null && player.HasBetaAccess;
    }

    private static bool HasPublishKey(HttpRequest request, IConfiguration config)
    {
        string key = config["Release:PublishKey"]
            ?? throw new InvalidOperationException("Release:PublishKey is not set (user secrets locally, env var on the server)");
        string sentKey = request.Headers["X-Publish-Key"].ToString();
        return key.Length > 0 && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(sentKey), Encoding.UTF8.GetBytes(key));
    }
}
