using System.Numerics;
using Nightclash.GameApi.Repositories;
using Nightclash.GameApi.Models;

namespace Nightclash.GameApi.Services;

public readonly record struct MatchPlayerSpawn(ulong Participant, int Row, Vector3 Position, float Yaw);

public readonly record struct MatchPlayerBinding(ulong Participant, int Slot, int Serial, uint Generation = 1);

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
    sealed record Replacement(int Index, uint Generation, Vector3 Position, float Yaw);
    Replacement? replacement;
    long retiredAt;

    // Serialize native removal and construction on separate game frames.
    // The old roster stays published until the replacement is fully created.
    public bool Respawn(ulong participant, uint generation, Vector3 position, float yaw)
    {
        var roster = bindings;
        if (arena || cancelled || failure != null || roster == null ||
            !float.IsFinite(position.LengthSquared()) || !float.IsFinite(yaw))
            return false;
        int index = Array.FindIndex(roster, b => b.Participant == participant);
        if (index < 0 || generation <= roster[index].Generation)
            return false;
        return Interlocked.CompareExchange(ref replacement, new(index, generation, position, yaw), null) == null;
    }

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
        var pending = Volatile.Read(ref replacement);
        if (loaded == 0 || loaded != world ||
            players.Where((_, i) => retiredAt == 0 || pending?.Index != i).Any(p => !p.StillOwned()))
        {
            failure = "World changed or a native player was removed";
            return;
        }
        if (bindings != null)
        {
            if (pending != null)
            {
                Replace(pending);
                return;
            }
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

    void Replace(Replacement request)
    {
        var session = SessionRepository.GetCurrent();
        if (session.Local is not { IsPlayerAtRoundtable: false } local || local.IsInArena ||
            local.MapId == uint.MaxValue || local.Handle != ownerHandle || !HawkRideService.CanMount)
            return;

        int index = request.Index;
        if (retiredAt == 0)
        {
            MatchDirections.SetPlayers([.. players.Where((_, i) => i != index)]);
            players[index].Release();
            retiredAt = Environment.TickCount64;
            return;
        }

        if (SessionRepository.ReadSlots(session) is not { } slots ||
            slots.Occupied.Any(s => s.Index == players[index].Index))
        {
            if (Environment.TickCount64 - retiredAt > 5000)
                failure = "Dead bot slot was not released";
            return;
        }
        var player = LocalMatchPlayer.Create(requests[index].Row) ??
            throw new InvalidOperationException("Could not recreate the dead match player");
        players[index] = player;
        buffers[index] = player.Input;
        player.Place(local, request.Position, request.Yaw);
        player.Ride.Request(Environment.TickCount64);
        MatchDirections.SetPlayers([.. players]);
        var roster = (MatchPlayerBinding[])bindings!.Clone();
        roster[index] = new(requests[index].Participant, player.Index, player.Serial, request.Generation);
        bindings = roster;
        retiredAt = 0;
        Volatile.Write(ref replacement, null);
    }

    public void Dispose() => cancelled = true;
}
