using System.Numerics;
using Nightclash.Mod.Models;
using Nightclash.Mod.Services;
using Nightclash.Shared.ModFlags;

namespace Nightclash.Mod.Modules;

/// <summary>
/// Fixed map entities identify bots across machines. Handles are local to a game.
/// The room owner controls deployment, respawn and elimination. Nightreign owns
/// the map characters' attacks, movement, damage and network replication.
/// </summary>
internal static class BotModule
{
    const string StateKey = "botState", ReadyKey = "botReady";
    enum Phase { Loading, Fighting, Respawning, Out }

    sealed class Bot(ulong id, int team)
    {
        public readonly ulong Id = id;
        public readonly int Slot = (int)id - 1;
        public readonly int Team = team;
        public Invader? Actor;
        public int InitialHp;
        public Phase State;
        public int Generation;
        public Vector3 Spawn;
        public long RespawnAt;
        public long MissingSince;
        public long LastMove;

        public void Present(bool enabled) => EventFlagRepository.Set(GameFlags.ExpeditionBots.Present(Slot), enabled);
        public void Fight(bool enabled) => EventFlagRepository.Set(GameFlags.ExpeditionBots.Fighting(Slot), enabled);

        public void Disable(Phase state)
        {
            Fight(false);
            Present(false);
            State = state;
        }

        public bool Deploy(Vector3 point, int generation, long now)
        {
            if (Actor is not { } actor || !actor.Configure(TeamTypeFor(this), point))
                return false;
            if (State == Phase.Respawning && !actor.RestoreHealth(InitialHp))
                return false;
            Spawn = point;
            LastMove = now;
            Generation = generation;
            State = Phase.Fighting;
            Fight(true);
            Log.Info($"[BOTS] B{Id} team {Team} deployed at {point}, HP {InitialHp}, generation {generation}");
            return true;
        }
    }

    static Bot[] bots = [];
    static ulong[] humans = [];
    static ulong lobby;
    static string tag = "";
    static long nextUpdate, started, lastReport, nextScan;
    static bool requested, ready, failed;
    static string published = "";

    public static bool HasBots => CustomRoomModule.IsPlaying && bots.Length > 0;
    public static bool CanDecide => !HasBots || ready && !failed &&
        bots.All(b => b.State != Phase.Loading && (b.State == Phase.Out || b.Actor != null));
    public static IEnumerable<ulong> StandingTeams => bots.Where(b => b.State == Phase.Fighting && b.Actor != null)
        .Select(b => (ulong)b.Team);
    internal static IEnumerable<Invader> Rivals => bots.Where(b => b.State == Phase.Fighting &&
        b.Team != MatchTeams.Own?.Team && b.Actor != null).Select(b => b.Actor!);
    internal static IEnumerable<(ulong Id, Invader? Actor, string State)> Roster =>
        bots.Select(b => (b.Id, b.State == Phase.Fighting ? b.Actor : null, b.State.ToString()));

    static TeamType TeamTypeFor(Bot bot) => bot.Team == MatchTeams.Own?.Team ? TeamType.Coop : TeamType.Indiscriminate;

    public static void Begin(ulong room, int round, RoomTeams teams)
    {
        Reset();
        lobby = room;
        tag = $"{round}:";
        humans = [.. teams.Humans];
        bots = [.. teams.Bots.Order().Select(id => new Bot(id, teams.TeamOf(id)!.Value))];
    }

    public static void Reset()
    {
        if (requested)
            foreach (Bot bot in bots)
                bot.Disable(Phase.Out);
        requested = ready = failed = false;
        started = nextUpdate = lastReport = nextScan = 0;
        published = "";
        bots = [];
    }

    static void Abort(string reason)
    {
        failed = true;
        Log.Error($"[BOTS] match cancelled: {reason}");
        ToastService.Show("Bot connection failed. Returning to the Roundtable.");
        if (CustomRoomModule.IsOwner)
            SteamService.SetData(lobby, StateKey, tag + "cancel");
        else
            SteamService.SetMemberData(lobby, ReadyKey, tag + "failed");
        foreach (Bot bot in bots)
            bot.Disable(Phase.Out);
        EventFlagRepository.Set(GameFlags.Arena.ReturnToRoundtableFlag, true);
    }

    static bool Bind(LocalPlayer local, long now)
    {
        List<Invader>? actors = null;
        bool complete = true;
        foreach (Bot bot in bots)
        {
            if (bot.State == Phase.Out)
                continue;
            if (bot.State == Phase.Respawning)
                bot.Present(true);
            bot.Actor = bot.Actor?.Refresh(local);
            if (bot.Actor == null && now >= nextScan)
            {
                actors ??= InvaderService.Scan(local);
                bot.Actor = actors.Find(a => a.ExpeditionSlot == bot.Slot);
            }
            if (bot.Actor is not { Hp: > 0 } actor || !actor.Configure(TeamTypeFor(bot), null))
            {
                complete = false;
                if (bot.MissingSince == 0)
                    bot.MissingSince = now;
                if (ready && now - bot.MissingSince > 10000)
                {
                    Abort($"B{bot.Id} lost its map character");
                    return false;
                }
                continue;
            }
            bot.MissingSince = 0;
            if (bot.InitialHp == 0)
            {
                bot.InitialHp = actor.Hp;
                Log.Info($"[BOTS] B{bot.Id} bound to entity {GameFlags.ExpeditionBots.Entity(bot.Slot)}, handle {actor.Handle:X}, HP {actor.Hp}");
            }
        }
        if (actors != null)
            nextScan = now + 1000;
        return complete;
    }

    public static void Update(Session session)
    {
        long now = Environment.TickCount64;
        if (!HasBots || failed || now < nextUpdate || session.Local is not { } local || MatchTeams.Own == null)
            return;
        nextUpdate = now + 200;
        bool host = CustomRoomModule.IsOwner;
        if (!requested)
        {
            requested = true;
            started = now;
            foreach (Bot bot in bots)
            {
                bot.Fight(false);
                bot.Present(true);
            }
            Log.Info($"[BOTS] activating {bots.Length} dedicated Limveld entities for {humans.Length} players");
        }

        string state = SteamService.GetData(lobby, StateKey);
        if (state == tag + "cancel" || (!host && SteamService.GetOwner(lobby) != CustomRoomModule.Current?.Owner))
        {
            Abort("host cancelled or left");
            return;
        }
        if (host && humans.Any(id => id != CustomRoomModule.OwnId && SteamService.GetMemberData(lobby, id, ReadyKey) == tag + "failed"))
        {
            Abort("a peer lost its bot roster");
            return;
        }
        if (!ready && now - started > 90000)
        {
            Abort("not every client loaded the bot roster and landed in time");
            return;
        }
        if (now - lastReport > 10000)
        {
            lastReport = now;
            Log.Info($"[BOTS] {tag} {string.Join(" | ", bots.Select(b => $"B{b.Id} {b.State} HP {b.Actor?.Hp} at {b.Actor?.Position}"))}");
        }
        if (!Bind(local, now) || IslandMapService.FrameShift is not { } shift)
            return;
        if (!ready)
        {
            if (SteamService.GetMemberData(lobby, CustomRoomModule.OwnId, ReadyKey) != tag)
                SteamService.SetMemberData(lobby, ReadyKey, tag);
            if (host && (humans.Any(id => id != CustomRoomModule.OwnId && SteamService.GetMemberData(lobby, id, ReadyKey) != tag)
                || !local.OnGround || local.IsDead || !IslandMapService.IsOnWalkableGround(local.Position, 6)))
                return;
        }

        if (host)
        {
            RunHost(session, local, now);
            string value = tag + BotSnapshot.Encode(bots.Select(b =>
                new BotSnapshot(b.Generation, (int)b.State, b.Spawn - shift)));
            if (value != published && SteamService.SetData(lobby, StateKey, value))
                published = value;
        }
        else
        {
            if (!state.StartsWith(tag, StringComparison.Ordinal) ||
                !BotSnapshot.TryDecode(state[tag.Length..], bots.Length, out var states))
                return;
            for (int i = 0; i < bots.Length; i++)
            {
                Bot bot = bots[i];
                var snapshot = states[i];
                Phase phase = (Phase)snapshot.Phase;
                if (bot.State == Phase.Out || snapshot.Generation < bot.Generation)
                    continue;
                if (phase is Phase.Out or Phase.Respawning)
                {
                    if (bot.State != phase)
                        bot.Disable(phase);
                }
                else if (phase == Phase.Fighting && snapshot.Generation > bot.Generation)
                {
                    if (!bot.Deploy(snapshot.Position + shift, snapshot.Generation, now))
                        return;
                }
            }
        }
        if (!ready && bots.All(b => b.State != Phase.Loading))
        {
            ready = true;
            ToastService.Show($"{bots.Length} bots in play");
        }
    }

    static void RunHost(Session session, LocalPlayer local, long now)
    {
        bool final = BattleRoyaleModule.IsDeathmatch;
        List<Vector3>? ground = null;
        foreach (Bot bot in bots)
        {
            if (bot.State == Phase.Out || bot.Actor is not { } actor)
                continue;
            if (bot.State == Phase.Fighting && actor.Hp <= 1)
            {
                KillFeedModule.ReportBotDeath(bot.Id, actor.LastAttacker, session.Players);
                bot.Disable(final ? Phase.Out : Phase.Respawning);
                bot.RespawnAt = now + 14000;
                Log.Info($"[BOTS] B{bot.Id} {bot.State}");
                continue;
            }
            if (bot.State == Phase.Respawning && final)
            {
                bot.Disable(Phase.Out);
                continue;
            }
            bool spawn = bot.State == Phase.Loading || bot.State == Phase.Respawning && now >= bot.RespawnAt;
            if (spawn)
            {
                if (local.IsDead || !local.OnGround)
                    continue;
                ground ??= InvaderService.EnemyGround(local);
                Vector3[] used = [.. bots.Where(b => b != bot && b.State == Phase.Fighting).Select(b => b.Spawn)];
                Vector3 point = BotLanding.Find(local.Position, (int)bot.Id, bots.Length, ground, used);
                bot.Deploy(point, bot.Generation + 1, now);
            }
            else if (final && bot.State == Phase.Fighting && now - bot.LastMove > 15000)
            {
                Vector3? target = session.Players.Where(p => !p.IsDead && MatchTeams.SideOf(p) != (ulong)bot.Team)
                    .MinBy(p => Vector3.DistanceSquared(actor.Position, p.Position))?.Position;
                target ??= bots.FirstOrDefault(b => b.Team != bot.Team && b.State == Phase.Fighting)?.Actor?.Position;
                if (target is { } point && Vector3.DistanceSquared(actor.Position, point) > 3600)
                    bot.Deploy(BotLanding.Find(point, (int)bot.Id, bots.Length, [], []), bot.Generation + 1, now);
            }
        }
    }
}
