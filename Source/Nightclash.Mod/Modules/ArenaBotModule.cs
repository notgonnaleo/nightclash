using System.Numerics;
using Nightclash.Mod.Models;
using Nightclash.Shared.ModFlags;

namespace Nightclash.Mod.Modules;

internal static class ArenaBotModule
{
    internal sealed class Contestant(int slot, Invader actor, bool ally, Vector3 spawn)
    {
        public readonly int Slot = slot;
        public readonly bool Ally = ally;
        public readonly int FullHp = actor.Hp;
        public readonly Vector3 Spawn = spawn;
        public Invader Actor = actor;
        public bool Out;

        public void SetFighting(bool enabled) => EventFlagRepository.Set(GameFlags.Arena.BotFighting(Slot), enabled);
    }

    static readonly List<Contestant> roster = [];
    static long nextScan;
    static bool requested;
    public static IReadOnlyList<Contestant> Roster => roster;
    public static bool HasRival => roster.Any(b => !b.Ally);

    public static bool Prepare(LocalPlayer local, long now)
    {
        if (!BotModule.HasBots || MatchmakingModule.Teams is not { } teams || MatchTeams.Own is not { } own)
            return true;
        if (roster.Count > 0)
            return true;
        if (!local.IsInArena || now < nextScan)
            return false;
        nextScan = now + 500;
        ulong[] ids = [.. teams.Bots.Order()];
        if (!requested)
        {
            for (int i = 0; i < ids.Length; i++)
                EventFlagRepository.Set(GameFlags.Arena.BotPresent(i), true);
            requested = true;
            return false;
        }

        // Placements are consecutive in the map's character list. Include disabled
        // slots in this ordering on builds that retain them in the set.
        var actors = InvaderService.Scan(local);
        if (actors.Count < ids.Length || actors.Take(ids.Length).Any(a => a.Hp <= 1))
            return false;
        for (int i = 0; i < ids.Length; i++)
        {
            int team = teams.TeamOf(ids[i])!.Value;
            int place = teams.Team(team).ToList().IndexOf(ids[i]);
            roster.Add(new Contestant(i, actors[i], team == own.Team, ArenaModule.SpawnAt(team, place)));
            Log.Info($"[ARENA] Bot {ids[i]} joined team {team}, handle {actors[i].Handle:X}, HP {actors[i].Hp}");
        }
        return true;
    }

    public static void ReturnToSpawn()
    {
        foreach (Contestant bot in roster)
            EventFlagRepository.Set(GameFlags.Arena.BotPresent(bot.Slot), true);
    }

    public static bool StartRound()
    {
        foreach (Contestant bot in roster)
        {
            if (bot.Actor.Refresh() is not { } actor ||
                !actor.Configure(bot.Ally ? TeamType.Coop : TeamType.Indiscriminate, bot.Spawn) ||
                !actor.RestoreHealth(bot.FullHp))
                return false;
            bot.Actor = actor;
            bot.Out = false;
        }
        foreach (Contestant bot in roster)
            bot.SetFighting(true);
        return true;
    }

    public static void StopRound()
    {
        foreach (Contestant bot in roster)
            bot.SetFighting(false);
    }

    public static void Reset()
    {
        if (!requested)
            return;
        for (int i = 0; i < GameFlags.Arena.BotSlots; i++)
        {
            EventFlagRepository.Set(GameFlags.Arena.BotFighting(i), false);
            EventFlagRepository.Set(GameFlags.Arena.BotPresent(i), false);
        }
        roster.Clear();
        requested = false;
        nextScan = 0;
    }
}
