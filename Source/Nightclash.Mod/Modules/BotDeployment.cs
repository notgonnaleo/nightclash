using System.Numerics;
using Nightclash.Mod.Models;
using Nightclash.Mod.Services;

namespace Nightclash.Mod.Modules;

// Mod thread. Human connections always finish before any bot can claim a free slot.
internal sealed class BotDeployment(BotSession bots, RoomTeams teams, MatchMode mode, BotMatchSync sync) : IDisposable
{
    MatchPlayerGroup? group;
    long nextFieldScan;
    List<Vector3> fieldEnemies = [];
    long started;
    readonly Dictionary<ulong, uint> health = [];
    bool bound, stopped, ended;

    // Once the verdict is final, world unload is expected. Never publish a
    // roster failure or arm the loss event on the way back to Roundtable.
    internal void Finish()
    {
        ended = true;
        group?.Dispose();
    }

    internal void ResetRound()
    {
        if (stopped || mode != MatchMode.Arena)
            return;
        health.Clear();
        sync.NextLife();
        group?.Dispose();
        group = null;
        bound = false;
        foreach (ulong id in teams.Bots)
            bots.Release(id);
    }

    internal void Update(Session session, long now)
    {
        if (ended)
            return;
        sync.Poll(now, bound, stopped);
        if (sync.Failed)
        {
            if (!stopped)
                Fail("The room could not retain all bot players");
            if (session.Local is { IsPlayerAtRoundtable: false } localPlayer && localPlayer.MapId != uint.MaxValue)
                EventFlagRepository.Set(Nightclash.Shared.ModFlags.GameFlags.Arena.LoseFlag, true);
            ended = true;
            return;
        }
        if (group == null)
        {
            if (MatchPlayerGroup.Releasing || (mode == MatchMode.Arena && !ArenaModule.OnSpawn))
                return;
            if (session.Local is not { IsPlayerAtRoundtable: false } local || local.MapId == uint.MaxValue ||
                local.IsInArena != (mode == MatchMode.Arena))
                return;
            foreach (ulong human in teams.Humans)
                if (!session.Players.Exists(p => p.SteamId == human && p.MapId != uint.MaxValue &&
                    !p.IsPlayerAtRoundtable && p.IsInArena == local.IsInArena))
                    return;
            var ids = teams.Bots.Order().ToArray();
            var requests = new MatchPlayerSpawn[ids.Length];
            Vector3[]? island = null;
            if (mode == MatchMode.BattleRoyale)
            {
                if (IslandMapService.FrameShift is not { } shift)
                    return;
                if (sync.Host)
                {
                    if (!IslandMapService.IsOnWalkableGround(local.Position, 2))
                        return;
                    island = IslandBotSpawns.Select(local.Position, ids.Length,
                        session.Players.Select(p => p.Position).ToArray(), IslandMapService.Cell);
                    if (island == null || !sync.PublishSpawns(IslandBotSpawns.Encode(island.Select(p => p - shift))))
                        return;
                }
                else
                {
                    if (sync.Spawns() is not { } payload || IslandBotSpawns.Decode(payload, ids.Length) is not { } points)
                        return;
                    island = points.Select(p => p + shift).ToArray();
                    if (island.Any(p => !IslandMapService.IsOnWalkableGround(p, 2)))
                        return;
                }
            }
            for (int i = 0; i < ids.Length; i++)
            {
                ulong id = ids[i];
                int team = teams.TeamOf(id)!.Value;
                int place = teams.Team(team).ToList().IndexOf(id);
                var (point, yaw) = island == null ? ArenaModule.Spawn(team, place) : (island[i], 0f);
                requests[i] = new(id, 30000 + ((int)id - 1) * 100, point, yaw);
            }
            started = now;
            group = MatchPlayerGroup.Start(local, requests);
            if (group == null)
                Fail("Game thread or native player layout unavailable");
            return;
        }

        if (group.Failure is { } reason)
        {
            Fail(reason);
            return;
        }
        if (bound)
        {
            if (sync.Ready)
                Drive(session, now, group);
            return;
        }
        if (now - started > 10000)
        {
            Fail("Timed out verifying player ownership");
            return;
        }
        if (group.Bindings is not { } created || SessionRepository.ReadSlots(session) is not { } slots)
            return;
        if (!created.All(b => slots.Occupied.Any(s => s.Index == b.Slot && s.LocalSerial == b.Serial)))
            return;
        foreach (var player in created)
            if (!bots.Bind(player.Participant, sync.Life, player.Slot, player.Serial, slots))
            {
                Fail($"Player b{player.Participant} failed ownership checks");
                return;
            }
        bound = bots.Ready;
        if (!bound)
        {
            Fail("Incomplete native roster");
            return;
        }
        Log.Info($"[BOTS] {created.Count} native players retained in {mode}");
    }

    void Drive(Session session, long now, MatchPlayerGroup players)
    {
        if (players.Bindings is not { } bindings)
            return;
        bool active = mode == MatchMode.Arena ? ArenaRoundModule.Fighting : BattleRoyaleCombatModule.Fighting;
        if (active && bots.Inputs.IsHost && mode == MatchMode.BattleRoyale &&
            now >= nextFieldScan && session.Local is { } local)
        {
            nextFieldScan = now + 750;
            fieldEnemies = SessionRepository.FieldBossPositions(local);
        }
        Span<VisiblePlayer> nearby = stackalloc VisiblePlayer[RoomMode.MaxPlayers];
        foreach (var binding in bindings)
        {
            BotObservation self = default;
            int count = 0;
            if (bots.Inputs.IsHost)
            {
                Player? actor = session.Players.Find(p => p.Slot == binding.Slot &&
                    MatchTeams.Participant(p) == binding.Participant);
                if (actor == null)
                    continue;
                if (active && health.TryGetValue(binding.Participant, out uint previous) && previous != actor.HealthPoints)
                {
                    ulong attacker = actor.LastAttacker;
                    var source = session.Players.Find(p => p.Handle == attacker);
                    string change = actor.HealthPoints > previous ? "recovered" :
                        source == null ? "source unknown" : $"last attacker p{source.Slot}";
                    Log.Info($"[BOTS] b{binding.Participant} p{actor.Slot} {actor.Team} HP {previous}->{actor.HealthPoints} {change}");
                }
                health[binding.Participant] = actor.HealthPoints;
                bool arena = mode == MatchMode.Arena;
                bool canAct = active && (arena ? !ArenaRoundModule.Eliminated(actor) :
                    actor.CombatState == 0 && actor.MapId != uint.MaxValue && !actor.IsDead);
                uint weapon = 0;
                try { weapon = actor.StartingRightWeapon; }
                catch (InvalidOperationException) { /* Use the character profile while loading. */ }
                Vector3? boss = null;
                float nearest = 30 * 30;
                foreach (var point in fieldEnemies)
                {
                    float distance = Vector3.DistanceSquared(point, actor.Position);
                    if (distance < nearest && Math.Abs(point.Y - actor.Position.Y) < 6)
                        (nearest, boss) = (distance, point);
                }
                // The game owns charges. Never use a pouch item as a substitute.
                self = new(actor.Position, (int)actor.HealthPoints, (int)actor.MaxHealthPoints,
                    // Unknown stamina still permits a normal attack request. The game
                    // checks the cost. Do not sprint until a live reading allows it.
                    SessionRepository.StaminaFraction(actor) ?? .4f, canAct, true,
                    arena ? (ArenaModule.Spawn(0, 0).Position + ArenaModule.Spawn(1, 0).Position) / 2 : null, false, weapon, boss);
                foreach (var other in session.Players)
                {
                    if (other.Slot == actor.Slot || other.IsDead || other.IsPlayerAtRoundtable)
                        continue;
                    if (arena ? ArenaRoundModule.Eliminated(other) :
                        other.IsInArena || other.MapId == uint.MaxValue ||
                        Vector3.DistanceSquared(actor.Position, other.Position) > 35 * 35)
                        continue;
                    ulong id = MatchTeams.Participant(other);
                    if (teams.TeamOf(id) is { } team && count < nearby.Length)
                        nearby[count++] = new(id, team, other.Position, !arena && other.CombatState == 1, false);
                }
            }
            if (bots.TryCommand(binding.Participant, sync.Life, now, self, nearby[..count], out var command))
                players.Submit(binding.Participant, command);
        }
    }

    void Fail(string reason)
    {
        Dispose();
        sync.Poll(Environment.TickCount64, false, true);
        Log.Error($"[BOTS] {reason}");
        ToastService.Show($"Bot creation failed: {reason}");
    }

    public void Dispose()
    {
        stopped = true;
        group?.Dispose();
        bots.Dispose();
    }
}
