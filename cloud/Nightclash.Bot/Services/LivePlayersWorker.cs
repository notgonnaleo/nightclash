using System.Diagnostics;
using Microsoft.Extensions.Options;
using NetCord.Gateway;
using Nightclash.Bot.Models;

namespace Nightclash.Bot.Services;

/// <summary>
/// Reads /v1/stats every 20 s and renames the locked voice channels under LIVE PLAYERS (e.g. "Roundtable: 26").
/// A channel is renamed only when its text changed and at least 310 s after its last rename, because Discord allows
/// 2 renames per channel every 10 minutes: a count is at most ~5 minutes behind the API.
/// </summary>
public sealed class LivePlayersWorker(
    GatewayClient discord,
    NightclashApiClient api,
    IOptions<DiscordOptions> options,
    ILogger<LivePlayersWorker> logger) : BackgroundService
{
    static readonly TimeSpan Tick = TimeSpan.FromSeconds(20);
    static readonly TimeSpan MinRenameGap = TimeSpan.FromSeconds(310);
    // NetCord sleeps through a 429 by itself: never let one rename hold the loop.
    static readonly TimeSpan RenameTimeout = TimeSpan.FromSeconds(20);
    // The API failing for longer than this shows "offline" instead of an old number (a short blip keeps the last one).
    static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(2);

    // Stat name as used in Discord:Channels (label and suffix around the value in the channel name, value from the stats).
    // CLOUD-6: the per-mode keys count every team size ("Battle Royale: 6 in match"); Solo / Duo / Trio stay in /v1/stats.
    static readonly Dictionary<string, (string Label, string Suffix, Func<StatsResponse, long> Value)> Stats = new()
    {
        ["Online"] = ("Online", "", s => s.Online),
        ["Menu"] = ("Menu", "", s => s.Menu),
        ["Searching"] = ("Searching", "", s => s.Searching),
        ["InMatch"] = ("In match", "", s => s.InMatch),
        ["Bots"] = ("Vs bots", "", s => s.Bots),
        ["BrInMatch"] = ("Battle Royale", " in match", s => s.Count("in_match", "br")),
        ["ArenaInMatch"] = ("Arena", " in match", s => s.Count("in_match", "arena")),
        ["FfaInMatch"] = ("Free for All", " in match", s => s.Count("in_match", "ffa")),
    };

    // Per channel: the last name Discord accepted, and when we last tried a rename (Stopwatch timestamp).
    readonly Dictionary<ulong, string> _lastNames = [];
    readonly Dictionary<ulong, long> _lastAttempt = [];

    StatsResponse? _stats;
    long _statsAt;
    bool _apiDown;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var opts = options.Value;

        foreach (var name in opts.Channels.Keys.Where(k => !Stats.ContainsKey(k)))
            logger.LogWarning("Discord:Channels:{Name} is not a known stat ({Known}), ignored", name, string.Join(", ", Stats.Keys));

        using var timer = new PeriodicTimer(Tick);
        do
        {
            var stats = await ReadStatsAsync(stoppingToken);
            foreach (var (key, channelId) in opts.Channels)
            {
                if (Stats.TryGetValue(key, out var stat))
                    await RenameAsync(channelId, stats is null ? $"{stat.Label}: offline" : $"{stat.Label}: {stat.Value(stats)}{stat.Suffix}", stoppingToken);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>The latest stats, the last good ones during a short API failure, or null once they are too old.</summary>
    async Task<StatsResponse?> ReadStatsAsync(CancellationToken ct)
    {
        try
        {
            _stats = await api.GetStatsAsync(ct) ?? throw new InvalidOperationException("/v1/stats returned no body");
            _statsAt = Stopwatch.GetTimestamp();
            if (_apiDown)
                logger.LogInformation("/v1/stats is back");
            _apiDown = false;
        }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            // Logged once per outage, not every 20 s.
            if (!_apiDown)
                logger.LogWarning(e, "/v1/stats failed");
            _apiDown = true;
        }

        return _stats is not null && Stopwatch.GetElapsedTime(_statsAt) <= StaleAfter ? _stats : null;
    }

    async Task RenameAsync(ulong channelId, string name, CancellationToken ct)
    {
        if (_lastNames.GetValueOrDefault(channelId) == name)
            return;
        if (_lastAttempt.TryGetValue(channelId, out var at) && Stopwatch.GetElapsedTime(at) < MinRenameGap)
            return;
        _lastAttempt[channelId] = Stopwatch.GetTimestamp();

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(RenameTimeout);
        try
        {
            await discord.Rest.ModifyGuildChannelAsync(channelId, c => c.Name = name, cancellationToken: timeout.Token);
            _lastNames[channelId] = name;
            logger.LogInformation("Channel {ChannelId} renamed to \"{Name}\"", channelId, name);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning("Rename of {ChannelId} to \"{Name}\" rate limited, next try in {Gap}", channelId, name, MinRenameGap);
        }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            logger.LogError(e, "Rename of {ChannelId} to \"{Name}\" failed, next try in {Gap}", channelId, name, MinRenameGap);
        }
    }
}
