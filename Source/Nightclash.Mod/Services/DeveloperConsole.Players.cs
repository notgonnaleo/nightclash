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
            ulong participant = MatchTeams.Participant(player);
            bool bot = RoomBot.IsBot(participant);
            string id = bot ? $"b{participant}" : $"p{player.Slot}";
            string name = bot ? RoomBot.Name(participant) : player.IsLocalPlayer ? "You" : player.SteamId == 0 ? "Player" : CustomRoomModule.NameOf(player.SteamId);
            bool sameMap = player.MapId == local.MapId || (!local.IsInArena && !local.IsPlayerAtRoundtable && !player.IsInArena && !player.IsPlayerAtRoundtable);
            yield return new(id, name, $"{player.Team} HP {player.HealthPoints}/{player.MaxHealthPoints}",
                sameMap && !player.IsDead && player.MapId != uint.MaxValue ? player.Position : null);
        }

    }

    static void ListParticipants()
    {
        if (session.Local is not { } local)
        {
            Print("Local player unavailable.");
            return;
        }
        if (CustomRoomModule.Current is { } room && !MatchmakingModule.InMatch)
            foreach (ulong id in room.Teams.Bots)
                Print($"b{id}  {RoomBot.Name(id)}  {CustomRoomModule.TeamName(room.Teams.TeamOf(id)!.Value)}  reserved, no native session");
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
            Print("Usage while alive: tp <ID from players>, e.g. tp p1");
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
