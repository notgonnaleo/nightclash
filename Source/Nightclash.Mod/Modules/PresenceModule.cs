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
        PresenceState state = PresenceState.Menu;
        MatchMode? mode = null;

        int? teamSize = null;
        var activity = MatchmakingModule.Activity;
        var room = CustomRoomModule.Current;
        if (activity != null)
        {
            state = activity.Value.Matched ? PresenceState.InMatch : PresenceState.Searching;
            mode = activity.Value.Mode;
            teamSize = activity.Value.TeamSize;
        }
        else if (snapshot.Local != null && !snapshot.Local.IsPlayerAtRoundtable && MatchModeModule.Current != MatchMode.None)
        {
            state = PresenceState.InMatch;
            mode = MatchModeModule.Current;
        }
        else if (room != null)
        {
            state = PresenceState.InRoom;
            mode = room.Mode.Match;
            teamSize = room.Mode.TeamPlaces ?? Math.Max(1, room.Size / room.Mode.TeamCount);
        }

        ulong localPlayerSteamId = SteamService.GetLocalInstanceSteamId();
        var request = new PresenceRequest()
        {
            SteamId = (long)localPlayerSteamId,
            GameName = SteamService.GetName(localPlayerSteamId),
            SaveSlot = SaveRepository.GetSaveSlot(),
            CharacterName = snapshot.Local != null ? snapshot.Local.GameName : null,
            ModVersion = ApiBuild.ModVersion,
            State = state,
            Mode = mode,
            TeamSize = teamSize,
        };

        // Sends when something changed (at most every 5 s, so a quick back-and-forth sends little), otherwise every 2 minutes.
        const long MinGapMs = 5_000;
        const long IntervalMs = 120_000;
        long now = Environment.TickCount64;
        long sinceLastMs = now - lastSentAtMs;
        bool firstBeat = lastRequest == null;
        bool changed = request != lastRequest;
        bool due = firstBeat || sinceLastMs >= IntervalMs || (changed && sinceLastMs >= MinGapMs);
        if (!due)
        {
            return;            
        }

        // Before the send: the next ticks must already see this beat as sent.
        lastRequest = request;
        lastSentAtMs = now;

        var response = await ApiClient.Post<PresenceRequest, PresenceResponse>("v1/presence", request);
    }

    /// <summary>
    /// Console `heartbeat`: the next tick sends a heartbeat, whatever changed and whenever the last one went.
    /// </summary>
    public static void SendOnNextTick()
    {
        lastRequest = null;
    }
}
