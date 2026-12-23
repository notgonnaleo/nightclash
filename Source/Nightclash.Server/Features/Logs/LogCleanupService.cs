using Dapper;
using Nightclash.Server.Services;
using Npgsql;

namespace Nightclash.Server.Features.Logs;

/// <summary>
/// Logs live 30 days (CLOUD.md §3.5): every 6 hours the older uploads lose their file, then their row.
/// </summary>
public sealed class LogCleanupService(NpgsqlDataSource db, IConfiguration config, IWebHostEnvironment env, ILogger<LogCleanupService> logger)
    : BackgroundService
{
    private sealed class OldLog
    {
        public long Id { get; init; }
        public string FilePath { get; init; } = "";
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(6));
        do
        {
            try
            {
                await UpdateOldLogs(stoppingToken);
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                logger.LogError(error, "Deleting the logs older than 30 days failed");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task UpdateOldLogs(CancellationToken ct)
    {
        const string OldLogsSql = "SELECT id, file_path FROM log_files WHERE uploaded_at < now() - interval '30 days'";
        const string DeleteSql = "DELETE FROM log_files WHERE id = ANY(@Ids)";

        await using var conn = await db.OpenConnectionAsync(ct);
        List<OldLog> old = [.. await conn.QueryAsync<OldLog>(new CommandDefinition(OldLogsSql, cancellationToken: ct))];
        if (old.Count == 0)
        {
            return;
        }

        string directory = BlobStorage.GetDirectory(config, env);
        foreach (OldLog log in old)
        {
            string fullPath = Path.Combine(directory, log.FilePath);
            if (File.Exists(fullPath)) // its folder can be gone too
            {
                File.Delete(fullPath);
                DeleteEmptyDirectory(Path.GetDirectoryName(fullPath)!);
            }
        }
        await conn.ExecuteAsync(new CommandDefinition(DeleteSql, new { Ids = old.Select(log => log.Id).ToArray() }, cancellationToken: ct));
        logger.LogInformation("Deleted {Count} log upload(s) older than 30 days", old.Count);
    }

    /// <summary>
    /// The folder of a player whose last log is gone.
    /// </summary>
    private static void DeleteEmptyDirectory(string directory)
    {
        if (Directory.EnumerateFileSystemEntries(directory).Any())
        {
            return;
        }
        try
        {
            Directory.Delete(directory);
        }
        catch (IOException)
        {
            // A new log of this player arrived in this moment.
        }
    }
}
