namespace Nightclash.Mod.Modules;

internal static class PlayerSlots
{
    static string? previous;
    static long nextSample;

    internal static string? Describe(Session session)
    {
        if (SessionRepository.ReadSlots(session) is not { } snapshot)
            return null;
        var teams = MatchmakingModule.Teams;
        List<string> lines = [$"{session.Role} {snapshot.Occupied.Count}/{snapshot.Capacity} native player slots, " +
            $"{snapshot.MemberCount} session members, {teams?.Bots.Count() ?? 0} room bot reservations"];
        foreach (PlayerSlot slot in snapshot.Occupied)
        {
            Player player = session.Players.First(p => p.Slot == slot.Index);
            string participant = slot.LocalSerial is { } serial ? $"local-session#{serial}" :
                slot.NetworkId == 0 ? "unbound" : slot.NetworkId.ToString();
            string team = teams?.TeamOf(MatchTeams.Participant(player)) is { } t ? CustomRoomModule.TeamName(t) : "unassigned";
            string data = slot.SharedData ? "shared" : slot.HasGameData ? "independent" : "absent";
            lines.Add($"p{slot.Index} {(player.IsLocalPlayer ? "local" : "remote")} {participant} {team} " +
                $"map={player.MapId:X} session={slot.SessionId:X} {slot.Kind} member={slot.IsMember} " +
                $"host={slot.IsHost} input={slot.Input} data={data} sharedSession={slot.SharedSession}");
        }
        foreach (ulong member in snapshot.Members)
        {
            int count = snapshot.Occupied.Count(s => s.NetworkId == member);
            if (count != 1)
                lines.Add($"member {member} has {count} players");
        }
        if (teams != null)
            foreach (ulong absent in teams.Humans.Except(snapshot.Members))
                lines.Add($"room player {absent} absent from native members");
        return string.Join("\n", lines);
    }

    public static void Observe(Session session)
    {
        if (MatchmakingModule.Teams == null)
        {
            if (previous != null)
                Log.Info("[SLOTS] match ended");
            previous = null;
            nextSample = 0;
            return;
        }
        long now = Environment.TickCount64;
        if (now < nextSample)
            return;
        nextSample = now + 200;
        string current = $"{MatchmakingModule.RoomMatchId} {MatchmakingModule.MatchedMode} " +
            (Describe(session) ?? "transition");
        if (current == previous)
            return;
        previous = current;
        Log.Info($"[SLOTS] {current.Replace("\n", " | ")}");
    }
}
