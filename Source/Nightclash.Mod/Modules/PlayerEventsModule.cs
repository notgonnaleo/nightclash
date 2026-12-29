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
    // The character loaded now (the main loop writes it, both threads read it): every event says which character did it.
    private static volatile string? characterName;
    private static volatile int saveSlot = -1;

    /// <summary>
    /// Something this game's player did. Only the fields of its type are given (PlayerEvent). With no character loaded it is not
    /// kept (every event belongs to a character).
    /// </summary>
    public static void AddPlayerEvent(PlayerEventType type, MatchMode? mode = null, int? teamSize = null, int? partySize = null,
        bool? isPublic = null, int? waitSeconds = null, int? slot = null)
    {
        const int WaitingMax = 200;

        string? name = characterName;
        int slotOfSave = saveSlot;
        if (waiting.Count >= WaitingMax || name == null || slotOfSave < 0)
        {
            return;
        }

        waiting.Enqueue(new PlayerEvent
        {
            Type = type,
            SaveSlot = slotOfSave,
            CharacterName = name,
            Mode = mode,
            TeamSize = teamSize,
            PartySize = partySize,
            Public = isPublic,
            WaitSeconds = waitSeconds,
            Slot = slot,
            OccurredAt = SteamClockService.GetTime(),
        });
    }

    public static async void Update(GameSnapshot session)
    {
        const long IntervalMs = 60_000;
        const int BatchMax = 50;

        int? slotNow = SaveRepository.GetSaveSlot();
        string? nameNow = session.Local != null ? session.Local.GameName : null;
        if (slotNow != null && !string.IsNullOrEmpty(nameNow))
        {
            characterName = nameNow;
            saveSlot = slotNow.Value;
        }
        else
        {
            characterName = null;
            saveSlot = -1;
        }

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
