using Nightclash.Mod.Models;
using Nightclash.Mod.Services;
using Nightclash.Mod.Services.Api;
using Nightclash.Shared.Models;

namespace Nightclash.Mod.Modules;

/// <summary>
/// The heartbeat (CLOUD.md §9): tells our API what this game is doing, so it can count the players online, in each queue (mode and
/// team size), in rooms and in matches. Sent as soon as that changes (at most every MinGapMs, so a quick back-and-forth sends
/// little), otherwise every `next_s` seconds the server asks for. Does nothing when the API is off.
/// </summary>
public static class PresenceModule
{
    private const long MinGapMs = 5_000;
    private const long NameRetryMs = 5_000;

    private static ulong steamId;
    private static string name = "";
    private static long nameAskedAtMs = -NameRetryMs;

    // The last heartbeat sent, and when the next one is due.
    private static (PresenceState State, GameMode? Mode, int? TeamSize, string Name)? last;
    private static long lastAtMs = -MinGapMs;
    private static long nextAtMs;
    private static long intervalMs = 120_000; // the server's next_s; written by the answer, on another thread

    public static void Update(GameSnapshot snapshot)
    {
        if (!ApiClient.IsOn)
            return;
        if (steamId == 0 && (steamId = SteamService.GetLocalInstanceSteamId()) == 0)
            return;
        long now = Environment.TickCount64;
        if (name == "" && now - nameAskedAtMs >= NameRetryMs)
        {
            nameAskedAtMs = now;
            name = SteamService.GetName(steamId);
        }

        (PresenceState state, GameMode? mode, int? teamSize) = Read(snapshot);
        (PresenceState State, GameMode? Mode, int? TeamSize, string Name) beat = (state, mode, mode is null ? null : teamSize, name);
        bool changed = beat != last;
        if (!(changed && now - lastAtMs >= MinGapMs) && now < nextAtMs)
            return;

        var request = new PresenceRequest
        {
            Schema = 2,
            SteamId = (long)steamId,
            State = state,
            ModVersion = ApiBuild.ModVersion,
            Name = name == "" ? null : name,
            Mode = beat.Mode,
            TeamSize = beat.TeamSize,
        };
        if (!ApiClient.Post("v1/presence", request, ApiJson.Default.PresenceRequest, ApiJson.Default.PresenceResponse,
                answer => Volatile.Write(ref intervalMs, Math.Clamp(answer.NextS, 30, 900) * 1000L)))
            return; // the API waits after a failure: try again on a later tick
        last = beat;
        lastAtMs = now;
        nextAtMs = now + Volatile.Read(ref intervalMs);
    }

    /// <summary>
    /// What the game is doing, from the modules that know it. The order matters: a room's match is the matchmaking's.
    /// </summary>
    private static (PresenceState State, GameMode? Mode, int? TeamSize) Read(GameSnapshot snapshot)
    {
        if (MatchmakingModule.Activity is { } activity)
            return (activity.Matched ? PresenceState.InMatch : PresenceState.Searching, ToGameMode(activity.Mode), activity.TeamSize);
        // An expedition on one of our cards that no queue or room started (a Seamless Co-op party made by hand).
        if (snapshot.Local is { IsPlayerAtRoundtable: false } && MatchModeModule.Current != MatchMode.None)
            return (PresenceState.InMatch, ToGameMode(MatchModeModule.Current), null);
        if (CustomRoomModule.Current is { } room)
            return (PresenceState.InRoom, ToGameMode(room.Mode.Match), room.Mode.TeamPlaces ?? Math.Max(1, room.Size / room.Mode.TeamCount));
        return (PresenceState.Menu, null, null);
    }

    private static GameMode? ToGameMode(MatchMode mode) => mode switch
    {
        MatchMode.BattleRoyale => GameMode.BattleRoyale,
        MatchMode.Arena => GameMode.Arena,
        MatchMode.FreeForAll => GameMode.FreeForAll,
        _ => null,
    };

    /// <summary>
    /// Console `api`: the last heartbeat sent.
    /// </summary>
    public static string Describe() =>
        last is { } beat
            ? $"heartbeat: {beat.State} {beat.Mode} {beat.TeamSize} as {steamId} \"{beat.Name}\", every {Volatile.Read(ref intervalMs) / 1000} s"
            : "heartbeat: none sent yet";
}
