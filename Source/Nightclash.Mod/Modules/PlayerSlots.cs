namespace Nightclash.Mod.Modules;

internal static class PlayerSlots
{
    static string? previous;

    internal static string? Describe(Session session)
    {
        if (SessionRepository.ReadSlots(session) is not { } snapshot)
            return null;
        int reserved = MatchmakingModule.Teams?.Bots.Count() ?? 0;
        string header = $"{snapshot.Occupied.Count}/{snapshot.Capacity} native player slots, " +
            $"{snapshot.MemberCount} session members, {reserved} room bot reservations";
        return string.Join("\n", new[] { header }.Concat(snapshot.Occupied.Select(slot =>
            $"p{slot.Index} {slot.SessionId:X} {slot.Kind} member={slot.IsMember} host={slot.IsHost} data={slot.HasGameData}")));
    }

    public static void Observe(Session session)
    {
        if (MatchmakingModule.Teams == null || session.Local == null)
        {
            previous = null;
            return;
        }
        string? current = Describe(session);
        if (current == null || current == previous)
            return;
        previous = current;
        Log.Info($"[SLOTS] {current.Replace("\n", " | ")}");
    }
}
