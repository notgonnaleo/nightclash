using Nightclash.Server.Services;
using Npgsql;

namespace Nightclash.Server.Features.Players;

/// <summary>
/// Every 10 minutes the players without a name get the one Steam has. The mod sends the name by itself, so this is only for the players on
/// a mod up to v0.4.8 and the ones who signed in but have not played yet.
/// </summary>
public sealed class PlayerNameService(NpgsqlDataSource db, IConfiguration config, ILogger<PlayerNameService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        string? apiKey = config["Steam:ApiKey"];
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            logger.LogWarning("Steam:ApiKey is not set (user secrets locally, env var on the server): players without a name stay without one");
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(10));
        do
        {
            try
            {
                await UpdateMissingNames(apiKey, stoppingToken);
            }
            catch (Exception error) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(error, "Getting the players' names from Steam failed");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task UpdateMissingNames(string apiKey, CancellationToken ct)
    {
        await using NpgsqlConnection conn = await db.OpenConnectionAsync(ct);
        List<long> steamIds = await PlayerRepository.GetSteamIdsWithoutName(conn, ct);
        foreach (long[] someIds in steamIds.Chunk(SteamService.MaxPlayersPerCall))
        {
            Dictionary<long, string> names = await SteamService.GetNames(someIds, apiKey, ct);
            await PlayerRepository.UpdateMissingNames(conn, names, ct);
            logger.LogInformation("Steam gave the name of {Found} of {Asked} player(s) without one", names.Count, someIds.Length);
        }
    }
}
