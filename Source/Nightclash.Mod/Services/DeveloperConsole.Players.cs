using System.Numerics;
using Nightclash.Mod.Models;
using Nightclash.Mod.Modules;

namespace Nightclash.Mod.Services;

internal static partial class DeveloperConsole
{
    sealed record Participant(string Id, string Name, string State, Vector3? Position);

    static IEnumerable<Participant> Participants(LocalPlayer local)
    {
        foreach (Player player in session.Players)
        {
            string name = player.IsLocalPlayer ? "You" : player.SteamId == 0 ? "Player" : CustomRoomModule.NameOf(player.SteamId);
            bool sameMap = player.MapId == local.MapId || (!local.IsInArena && !local.IsPlayerAtRoundtable && !player.IsInArena && !player.IsPlayerAtRoundtable);
            yield return new($"p{player.Slot}", name, $"{player.Team} HP {player.HealthPoints}/{player.MaxHealthPoints}",
                sameMap && !player.IsDead && player.MapId != uint.MaxValue ? player.Position : null);
        }

        if (!BotModule.HasBots || MatchmakingModule.Teams is not { } teams)
            yield break;
        bool arena = MatchmakingModule.MatchedMode == MatchMode.Arena;
        foreach (var bot in BotModule.Roster)
        {
            var fighter = arena ? ArenaBotModule.Roster.FirstOrDefault(b => b.Slot + 1 == (int)bot.Id) : null;
            Invader? actor = arena ? fighter?.Actor.Refresh() : bot.Actor?.Refresh(local);
            bool eliminated = arena ? fighter?.Out == true : bot.State == "Out";
            if (actor == null && !eliminated && (arena || bot.State == "Loading"))
                continue;
            string state = eliminated ? "out" : actor != null ? $"HP {actor.Hp}" : bot.State;
            string team = CustomRoomModule.TeamName(teams.TeamOf(bot.Id)!.Value);
            yield return new($"b{bot.Id}", RoomBot.Name(bot.Id), $"{team} {state}",
                !eliminated && actor is { Hp: > 0 } ? actor.Position : null);
        }
    }

    static int pendingBots;
    static long nextRosterCheck;

    static void UpdateParticipantList()
    {
        if (panel == 0 || !BotModule.HasBots)
            pendingBots = 0;
        if (pendingBots == 0 || Environment.TickCount64 < nextRosterCheck)
            return;
        nextRosterCheck = Environment.TickCount64 + 250;
        if (CountPending() != pendingBots)
            ListParticipants();
    }

    static int CountPending() => !BotModule.HasBots ? 0 :
        MatchmakingModule.MatchedMode == MatchMode.Arena
            ? BotModule.Roster.Count() - ArenaBotModule.Roster.Count
            : BotModule.Roster.Count(b => b.State == "Loading");

    static void ListParticipants()
    {
        if (session.Local is not { } local)
        {
            Print("Local player unavailable.");
            return;
        }
        pendingBots = CountPending();
        if (BotModule.HasBots)
        {
            int total = BotModule.Roster.Count();
            string progress = pendingBots == 0 ? "" :
                MatchmakingModule.MatchedMode == MatchMode.Arena ? "  Loading Arena" :
                "  Deploying shared bots after landing";
            Print($"Bots assigned {total - pendingBots}/{total}{progress}");
        }
        foreach (var entry in Participants(local))
        {
            string where = entry.Position is { } p
                ? $"X {p.X:F1} Y {p.Y:F1} Z {p.Z:F1}   {Vector3.Distance(local.Position, p):F0} m"
                : "unavailable";
            Print($"{entry.Id}  {entry.Name}  {entry.State}  {where}");
        }
    }

    static void TeleportToParticipant(string[] args)
    {
        if (args.Length != 1 || session.Local is not { } local || local.IsDead || local.MapId == uint.MaxValue)
        {
            Print("Usage while alive: tp <ID from players>, e.g. tp b1");
            return;
        }
        var target = Participants(local).FirstOrDefault(entry => entry.Id.Equals(args[0], StringComparison.OrdinalIgnoreCase));
        if (target == null || target.Id == $"p{local.Slot}" || target.Position is not { } point || !float.IsFinite(point.LengthSquared()))
        {
            Print("Choose another living, loaded participant. Run players to see IDs.");
            return;
        }
        local.Teleport(point + Vector3.UnitY, null);
        Print($"Teleported to {target.Name} ({target.Id}).");
    }
}
