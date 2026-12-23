using System.Data;
using Dapper;
using Nightclash.Shared.Models;

namespace Nightclash.Server.Features.Releases;

/// <summary>
/// The published versions of the mod and of the launcher. Every method works on one product at a time.
/// </summary>
public static class ReleaseRepository
{
    /// <summary>
    /// The newest release of each channel, stable first.
    /// </summary>
    public static async Task<List<ReleaseData>> GetNewestReleases(IDbConnection conn, ProductType productType, bool withBeta,
        CancellationToken ct)
    {
        const string NewestSql = """
            SELECT DISTINCT ON (channel) *
            FROM releases
            WHERE product_type = @ProductType AND (channel = @Stable OR @WithBeta)
            ORDER BY channel, id DESC
            """;

        IEnumerable<ReleaseData> releases = await conn.QueryAsync<ReleaseData>(new CommandDefinition(
            NewestSql,
            new { ProductType = (short)productType, Stable = (short)ReleaseChannel.Stable, WithBeta = withBeta },
            cancellationToken: ct));
        return releases.ToList();
    }

    /// <summary>
    /// The release with that version, or null.
    /// </summary>
    public static Task<ReleaseData?> GetRelease(IDbConnection conn, ProductType productType, string version, CancellationToken ct)
    {
        const string ReleaseSql = "SELECT * FROM releases WHERE product_type = @ProductType AND version = @Version";

        return conn.QuerySingleOrDefaultAsync<ReleaseData>(new CommandDefinition(
            ReleaseSql,
            new { ProductType = (short)productType, Version = version },
            cancellationToken: ct));
    }

    /// <summary>
    /// Adds a release. False when that version of the product already exists.
    /// </summary>
    public static async Task<bool> AddRelease(IDbConnection conn, IDbTransaction transaction, ReleaseData release, CancellationToken ct)
    {
        const string AddSql = """
            INSERT INTO releases (product_type, version, channel, published, notes, file_name, file_path, url, sha256, size_bytes,
                seamless_coop_version, seamless_coop_sha256)
            VALUES (@ProductType, @Version, @Channel, @Published, @Notes, @FileName, @FilePath, @Url, @Sha256, @SizeBytes,
                @SeamlessCoopVersion, @SeamlessCoopSha256)
            ON CONFLICT (product_type, version) DO NOTHING
            """;

        return await conn.ExecuteAsync(new CommandDefinition(AddSql, release, transaction, cancellationToken: ct)) == 1;
    }

    /// <summary>
    /// Only the newest betas of the product keep their zip: the older ones stay in the table without one. The paths of the zips to
    /// delete.
    /// </summary>
    public static async Task<List<string>> UpdateOldBetas(IDbConnection conn, IDbTransaction transaction, ProductType productType,
        CancellationToken ct)
    {
        const int KeptBetas = 3;

        const string UpdateSql = """
            UPDATE releases
            SET file_path = NULL
            FROM (
                SELECT id, file_path FROM releases
                WHERE product_type = @ProductType AND channel = @Beta AND file_path IS NOT NULL
                ORDER BY id DESC
                OFFSET @KeptBetas) AS old
            WHERE releases.id = old.id
            RETURNING old.file_path
            """;

        IEnumerable<string> paths = await conn.QueryAsync<string>(new CommandDefinition(
            UpdateSql,
            new { ProductType = (short)productType, Beta = (short)ReleaseChannel.Beta, KeptBetas },
            transaction,
            cancellationToken: ct));
        return paths.ToList();
    }
}
