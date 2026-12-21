using System.Collections.Concurrent;
using Nightclash.Mod.Services;
using Nightclash.Shared.Models;

namespace Nightclash.Mod.Modules;

/// <summary>
/// Sends what this game's player does outside a match (rooms, invites, the queue, loadouts) to our API (POST /v1/events, CLOUD.md):
/// the modules add each event where it happens, and the waiting ones go in one batch about once a minute. A batch that fails is
/// dropped, as every send to our API is an extra.
/// </summary>
public static class PlayerEventsModule
{
    // Added from the mod thread and the game thread (a loadout put on).
    private static readonly ConcurrentQueue<PlayerEvent> waiting = new();
    private static long lastSentAtMs;
    private static bool sending;

    /// <summary>
    /// Something this game's player did. Only the fields of its type are given (PlayerEvent).
    /// </summary>
    public static void AddPlayerEvent(PlayerEventType type, MatchMode? mode = null, int? teamSize = null, int? partySize = null,
        bool? isPublic = null, int? waitSeconds = null, int? slot = null)
    {
        const int WaitingMax = 200;

        if (waiting.Count >= WaitingMax)
        {
            return;
        }

        waiting.Enqueue(new PlayerEvent
        {
            Type = type,
            Mode = mode,
            TeamSize = teamSize,
            PartySize = partySize,
            Public = isPublic,
            WaitSeconds = waitSeconds,
            Slot = slot,
            OccurredAt = DateTimeOffset.Now,
        });
    }

    public static async void Update()
    {
        const long IntervalMs = 60_000;
        const int BatchMax = 50;

        long now = Environment.TickCount64;
        if (sending || waiting.IsEmpty || now - lastSentAtMs < IntervalMs)
        {
            return;
        }

        ulong steamId = SteamService.GetLocalInstanceSteamId();
        if (steamId == 0)
        {
            return; // Steam is not up yet: the events wait
        }

        lastSentAtMs = now;
        var events = new List<PlayerEvent>();
        while (events.Count < BatchMax && waiting.TryDequeue(out PlayerEvent? next))
        {
            events.Add(next);
        }

        var request = new PlayerEventsRequest
        {
            SteamId = (long)steamId,
            GameName = SteamService.GetName(steamId),
            ModVersion = ApiBuild.ModVersion,
            Events = events,
        };

        sending = true;
        bool sent = await ApiClient.Post("v1/events", request);
        sending = false;
        if (sent)
        {
            Log.Info($"[PLAYER EVENTS] {events.Count} event(s) sent: {string.Join(", ", events.Select(playerEvent => playerEvent.Type))}");
        }
    }
}
