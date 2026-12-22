using System.Data;
using Dapper;
using Nightclash.Shared.Models;

namespace Nightclash.Server.Features.Releases;

/// <summary>
/// The published versions of the mod.
/// </summary>
public static class ReleaseRepository
{
    /// <summary>
    /// The newest release of each channel, stable first.
    /// </summary>
    public static async Task<List<ReleaseData>> GetNewestReleases(IDbConnection conn, bool withBeta, CancellationToken ct)
    {
        const string NewestSql = """
            SELECT DISTINCT ON (channel) *
            FROM releases
            WHERE channel = @Stable OR @WithBeta
            ORDER BY channel, id DESC
            """;

        IEnumerable<ReleaseData> releases = await conn.QueryAsync<ReleaseData>(new CommandDefinition(
            NewestSql,
            new { Stable = (short)ReleaseChannel.Stable, WithBeta = withBeta },
            cancellationToken: ct));
        return releases.ToList();
    }

    /// <summary>
    /// The release with that version, or null.
    /// </summary>
    public static Task<ReleaseData?> GetRelease(IDbConnection conn, string version, CancellationToken ct)
    {
        const string ReleaseSql = "SELECT * FROM releases WHERE version = @Version";

        return conn.QuerySingleOrDefaultAsync<ReleaseData>(new CommandDefinition(ReleaseSql, new { Version = version }, cancellationToken: ct));
    }

    /// <summary>
    /// Adds a release. False when that version already exists.
    /// </summary>
    public static async Task<bool> AddRelease(IDbConnection conn, IDbTransaction transaction, ReleaseData release, CancellationToken ct)
    {
        const string AddSql = """
            INSERT INTO releases (version, channel, published, notes, file_name, file_path, url, sha256, size_bytes,
                seamless_coop_version, seamless_coop_sha256)
            VALUES (@Version, @Channel, @Published, @Notes, @FileName, @FilePath, @Url, @Sha256, @SizeBytes,
                @SeamlessCoopVersion, @SeamlessCoopSha256)
            ON CONFLICT (version) DO NOTHING
            """;

        return await conn.ExecuteAsync(new CommandDefinition(AddSql, release, transaction, cancellationToken: ct)) == 1;
    }

    /// <summary>
    /// Only the newest betas keep their zip: the older ones stay in the table without one. The paths of the zips to delete.
    /// </summary>
    public static async Task<List<string>> UpdateOldBetas(IDbConnection conn, IDbTransaction transaction, CancellationToken ct)
    {
        const int KeptBetas = 3;

        const string UpdateSql = """
            UPDATE releases
            SET file_path = NULL
            FROM (
                SELECT id, file_path FROM releases
                WHERE channel = @Beta AND file_path IS NOT NULL
                ORDER BY id DESC
                OFFSET @KeptBetas) AS old
            WHERE releases.id = old.id
            RETURNING old.file_path
            """;

        IEnumerable<string> paths = await conn.QueryAsync<string>(new CommandDefinition(
            UpdateSql,
            new { Beta = (short)ReleaseChannel.Beta, KeptBetas },
            transaction,
            cancellationToken: ct));
        return paths.ToList();
    }
}
