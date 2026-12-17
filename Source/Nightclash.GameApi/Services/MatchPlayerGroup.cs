using System.Numerics;
using Nightclash.GameApi.Repositories;
using Nightclash.GameApi.Models;

namespace Nightclash.GameApi.Services;

public readonly record struct MatchPlayerSpawn(ulong Participant, int Row, Vector3 Position, float Yaw);

public readonly record struct MatchPlayerBinding(ulong Participant, int Slot, int Serial);

/// <summary>One match's player allocations. The game thread owns all native operations.</summary>
public sealed class MatchPlayerGroup : IDisposable
{
    static MatchPlayerGroup? current;
    readonly MatchPlayerSpawn[] requests;
    readonly List<LocalMatchPlayer> players = [];
    readonly uint map;
    readonly bool arena;
    readonly ulong ownerHandle;
    long world;
    long nextReport;

    public bool Submit(ulong participant, PlayerCommand command)
    {
        if (cancelled || failure != null || bindings == null)
            return false;
        int index = Array.FindIndex(requests, r => r.Participant == participant);
        if (index < 0)
            return false;
        buffers[index].Submit(command, Environment.TickCount64);
        return true;
    }

    readonly PlayerInputBuffer[] buffers;
    int stableFrames;
    volatile bool cancelled;
    volatile string? failure;
    volatile MatchPlayerBinding[]? bindings;

    MatchPlayerGroup(uint map, bool arena, ulong ownerHandle, MatchPlayerSpawn[] requests)
    {
        this.map = map;
        this.arena = arena;
        this.ownerHandle = ownerHandle;
        this.requests = requests;
        buffers = new PlayerInputBuffer[requests.Length];
    }

    public static bool Releasing => Volatile.Read(ref current) is { cancelled: true };
    public string? Failure => failure;
    public IReadOnlyList<MatchPlayerBinding>? Bindings => cancelled ? null : bindings;
    public static bool Available
    {
        get
        {
            try { return GameThreadService.RunsEveryFrame && LocalMatchPlayer.LayoutMatches && MatchDirections.Supported; }
            catch (InvalidOperationException) { return false; }
        }
    }

    public static MatchPlayerGroup? Start(Models.LocalPlayer local, MatchPlayerSpawn[] requests)
    {
        if (!Available || local.IsPlayerAtRoundtable || local.MapId == uint.MaxValue ||
            requests.Length is < 1 or > 5 || requests.Any(r => r.Participant == 0 || r.Row < 0 ||
                !float.IsFinite(r.Position.LengthSquared()) || !float.IsFinite(r.Yaw)) ||
            requests.DistinctBy(r => r.Participant).Count() != requests.Length)
            return null;
        var group = new MatchPlayerGroup(local.MapId, local.IsInArena, local.Handle, [.. requests]);
        return Interlocked.CompareExchange(ref current, group, null) == null ? group : null;
    }

    internal static void OnFrame()
    {
        var group = Volatile.Read(ref current);
        if (group == null)
            return;
        try
        {
            if (!group.cancelled)
                group.Advance();
        }
        catch (Exception error)
        {
            group.failure = error.Message;
        }
        if (!group.cancelled && group.failure == null)
            return;

        MatchDirections.SetPlayers([]);
        group.bindings = null;
        for (int i = group.players.Count - 1; i >= 0; i--)
        {
            try { group.players[i].Release(); }
            catch (Exception error) { Log.Error($"[BOTS] native release failed: {error.Message}"); }
        }
        group.players.Clear();
        Interlocked.CompareExchange(ref current, null, group);
    }

    void Advance()
    {
        long loaded = SessionRepository.GetWorldId();
        if (world == 0)
            world = loaded;
        if (loaded == 0 || loaded != world || players.Any(p => !p.StillOwned()))
        {
            failure = "World changed or a native player was removed";
            return;
        }
        if (bindings != null)
        {
            foreach (var player in players)
                if (player.InputError != null || !player.Controls(player.Controller))
                {
                    failure = player.InputError ?? "Lost independent player input";
                    return;
                }
            long now = Environment.TickCount64;
            if (now >= nextReport)
            {
                nextReport = now + 5000;
                try { Log.Info("[BOTS] pad polls " + string.Join(" | ", players.Select(p => p.Describe()))); }
                catch (InvalidOperationException) { /* Diagnostics must not end a match during a transition. */ }
            }
            return;
        }

        var session = SessionRepository.GetCurrent();
        if (session.Local is not { } local || local.Handle != ownerHandle || local.IsPlayerAtRoundtable ||
            local.IsInArena != arena || (arena && local.MapId != map) || local.MapId == uint.MaxValue)
        {
            failure = "The local player changed during allocation";
            return;
        }
        if (players.Count < requests.Length)
        {
            if (SessionRepository.ReadSlots(session) is not { } slots ||
                slots.Capacity - slots.Occupied.Count < requests.Length - players.Count)
            {
                failure = "Insufficient independent native slots";
                return;
            }
            var request = requests[players.Count];
            MatchDirections.Install();
            var player = LocalMatchPlayer.Create(request.Row);
            if (player == null)
            {
                failure = $"Native construction failed for b{request.Participant}";
                return;
            }
            buffers[players.Count] = player.Input;
            players.Add(player);
            MatchDirections.SetPlayers([.. players]);
            player.Place(local, request.Position, request.Yaw);
            if (!arena)
            {
                if (!HawkRideService.CanMount)
                    throw new InvalidOperationException("Battle Royale hawk script is unavailable");
                player.Ride.Request(Environment.TickCount64);
            }
            return;
        }
        // Never acknowledge a constructor result in the frame it was created.
        if (++stableFrames >= 3)
        {
            bindings = players.Select((p, i) => new MatchPlayerBinding(requests[i].Participant, p.Index, p.Serial)).ToArray();
        }
    }

    public void Dispose() => cancelled = true;
}
