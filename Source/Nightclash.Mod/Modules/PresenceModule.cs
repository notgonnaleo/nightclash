using Nightclash.Mod.Models;
using Nightclash.Mod.Services;
using Nightclash.Shared.Models;

namespace Nightclash.Mod.Modules;

public static class PresenceModule
{
    // The last heartbeat sent, and when.
    private static PresenceRequest? lastRequest;
    private static long lastSentAtMs;

    public static async void Update(GameSnapshot snapshot)
    {
        var presence = GetPresence(MatchmakingModule.Activity, snapshot.Local, MatchModeModule.Current, CustomRoomModule.Current);

        ulong localPlayerSteamId = SteamService.GetLocalInstanceSteamId();
        var request = new PresenceRequest()
        {
            SteamId = (long)localPlayerSteamId,
            GameName = SteamService.GetName(localPlayerSteamId),
            SaveSlot = SaveRepository.GetSaveSlot(),
            CharacterName = snapshot.Local != null ? snapshot.Local.GameName : null,
            ModVersion = ApiBuild.ModVersion,
            State = presence.State,
            Mode = presence.Mode,
            TeamSize = presence.TeamSize,
        };

        long now = Environment.TickCount64;
        if (!IsHeartbeatDue(isFirst: lastRequest == null, hasChanged: request != lastRequest, now - lastSentAtMs))
        {
            return;            
        }

        // Before the send: the next ticks must already see this beat as sent.
        lastRequest = request;
        lastSentAtMs = now;

        var response = await ApiClient.Post<PresenceRequest, PresenceResponse>("v1/presence", request);
    }

    /// <summary>
    /// What the player is doing, in this order: a search or a found match, a match the matchmaking did not start, a room, the menu.
    /// </summary>
    internal static (PresenceState State, MatchMode? Mode, int? TeamSize) GetPresence(
        (MatchMode Mode, int TeamSize, bool Matched)? activity, Player? local, MatchMode currentMode, CustomRoom? room)
    {
        if (activity != null)
        {
            return (activity.Value.Matched ? PresenceState.InMatch : PresenceState.Searching, activity.Value.Mode, activity.Value.TeamSize);
        }
        if (local != null && !local.IsPlayerAtRoundtable && currentMode != MatchMode.None)
        {
            return (PresenceState.InMatch, currentMode, null);
        }
        if (room != null)
        {
            return (PresenceState.InRoom, room.Mode.Match, room.Mode.TeamPlaces ?? Math.Max(1, room.Size / room.Mode.TeamCount));
        }
        return (PresenceState.Menu, null, null);
    }

    /// <summary>
    /// Sends when something changed (at most every 5 s, so a quick back-and-forth sends little), otherwise every 2 minutes.
    /// </summary>
    internal static bool IsHeartbeatDue(bool isFirst, bool hasChanged, long sinceLastMs)
    {
        const long MinGapMs = 5_000;
        const long IntervalMs = 120_000;

        return isFirst || sinceLastMs >= IntervalMs || (hasChanged && sinceLastMs >= MinGapMs);
    }

    /// <summary>
    /// Console `heartbeat`: the next tick sends a heartbeat, whatever changed and whenever the last one went.
    /// </summary>
    public static void SendOnNextTick()
    {
        lastRequest = null;
    }
}
