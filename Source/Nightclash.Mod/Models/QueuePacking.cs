namespace Nightclash.Mod.Models;

/// <summary>
/// A party in the queue: its leader's Steam id (the player's own for a player alone) and how many players it has.
/// </summary>
public readonly record struct QueueTicket(ulong Party, int Size);

/// <summary>
/// Puts the queue's parties into teams. Pure: no Steam, no game.
/// A match has TeamsFor(need, teamSize) teams of teamSize places (a need that is not a multiple of the team size gets one short
/// team). A party is never split. The tickets are sorted by size (largest first), then by party id, and each goes into the first
/// team with room, so every game that sees the same tickets gets the same teams. For parties of 1 to 3 this always finds a packing
/// when there is one.
/// </summary>
public static class QueuePacking
{
    public static int TeamsFor(int need, int teamSize) => (need + Math.Max(teamSize, 1) - 1) / Math.Max(teamSize, 1);

    /// <summary>
    /// The team (0 = the first) of every party, or null when the tickets do not fit `teams` teams of `teamSize` places.
    /// </summary>
    public static Dictionary<ulong, int>? Pack(IEnumerable<QueueTicket> tickets, int teamSize, int teams)
    {
        int[] room = Enumerable.Repeat(teamSize, teams).ToArray();
        var packed = new Dictionary<ulong, int>();
        foreach (QueueTicket ticket in tickets.OrderByDescending(ticket => ticket.Size).ThenBy(ticket => ticket.Party))
        {
            if (ticket.Size < 1 || ticket.Size > teamSize)
                return null;
            int team = Array.FindIndex(room, places => places >= ticket.Size);
            if (team < 0)
                return null;
            room[team] -= ticket.Size;
            packed[ticket.Party] = team;
        }
        return packed;
    }

    /// <summary>
    /// Everybody in the queue lobby can play: `playerTickets` is the ticket of each player there, and no party misses one of its
    /// players. A player whose ticket did not arrive yet has party 0.
    /// </summary>
    public static bool IsComplete(IReadOnlyCollection<QueueTicket> playerTickets)
    {
        if (playerTickets.Any(ticket => ticket.Party == 0 || ticket.Size < 1))
        {
            return false;
        }
        return playerTickets.GroupBy(ticket => ticket.Party).All(party => party.Count() == party.Last().Size);
    }

    /// <summary>
    /// Who hosts the match: the leader of the largest party, whose players are already together in its lobby. The queue lobby's
    /// owner when everyone is alone.
    /// </summary>
    public static ulong GetHost(IEnumerable<QueueTicket> tickets, ulong owner)
    {
        return tickets.Where(ticket => ticket.Size > 1).OrderByDescending(ticket => ticket.Size).ThenBy(ticket => ticket.Party)
            .Select(ticket => ticket.Party).FirstOrDefault(owner);
    }

    /// <summary>
    /// The largest party (0 to teamSize players) that can still come in, with the match at most `need` players and still packed
    /// into teams. 0 = nobody.
    /// </summary>
    public static int Fit(IReadOnlyCollection<QueueTicket> tickets, int teamSize, int need)
    {
        int total = tickets.Sum(ticket => ticket.Size);
        int teams = TeamsFor(need, teamSize);
        for (int size = teamSize; size >= 1; size--)
            if (total + size <= need && Pack(tickets.Append(new QueueTicket(ulong.MaxValue, size)), teamSize, teams) is not null)
                return size;
        return 0;
    }

    /// <summary>
    /// The parties to send away so that the rest packs and is at most `need` players: the highest party id first, never `keep`
    /// (the owner's own party). Empty when everything fits.
    /// </summary>
    public static List<ulong> Bounce(IReadOnlyCollection<QueueTicket> tickets, int teamSize, int need, ulong keep)
    {
        int teams = TeamsFor(need, teamSize);
        List<QueueTicket> rest = [.. tickets];
        List<ulong> bounced = [];
        while (rest.Sum(ticket => ticket.Size) > need || Pack(rest, teamSize, teams) is null)
        {
            QueueTicket[] candidates = [.. rest.Where(ticket => ticket.Party != keep)];
            if (candidates.Length == 0)
                break;
            QueueTicket victim = candidates.MaxBy(ticket => ticket.Party);
            rest.Remove(victim);
            bounced.Add(victim.Party);
        }
        return bounced;
    }

    // ---- Free-for-All: everyone alone, so a party is split into rivals and only the number of players counts ----

    /// <summary>
    /// The largest party (0 to MaxParty players) that can still come in with the match at most `need` players. 0 = nobody.
    /// </summary>
    public static int FreeForAllFit(IReadOnlyCollection<QueueTicket> tickets, int need) =>
        Math.Clamp(need - tickets.Sum(ticket => ticket.Size), 0, MaxParty);

    /// <summary>
    /// The parties to send away so that the rest is at most `need` players: the highest party id first, never `keep`.
    /// </summary>
    public static List<ulong> FreeForAllBounce(IReadOnlyCollection<QueueTicket> tickets, int need, ulong keep)
    {
        List<QueueTicket> rest = [.. tickets];
        List<ulong> bounced = [];
        while (rest.Sum(ticket => ticket.Size) > need)
        {
            QueueTicket[] candidates = [.. rest.Where(ticket => ticket.Party != keep)];
            if (candidates.Length == 0)
                break;
            QueueTicket victim = candidates.MaxBy(ticket => ticket.Party);
            rest.Remove(victim);
            bounced.Add(victim.Party);
        }
        return bounced;
    }

    /// <summary>
    /// Every player a team of their own, by Steam id: the same order in every game, which also gives each their spawn.
    /// </summary>
    public static RoomTeams FreeForAllTeams(IEnumerable<ulong> players) =>
        RoomTeams.Parse(string.Join(';', players.Distinct().Order()));

    /// <summary>
    /// A Seamless Co-op party has at most this many players.
    /// </summary>
    const int MaxParty = 3;

    /// <summary>
    /// The teams as a RoomTeams: each team's players party by party (lowest party id first), each party's players by Steam id.
    /// </summary>
    public static RoomTeams ToTeams(Dictionary<ulong, int> packed, int teams, IEnumerable<(ulong Player, ulong Party)> players)
    {
        var lists = Enumerable.Range(0, teams).Select(_ => new List<ulong>()).ToArray();
        foreach (var (player, party) in players.OrderBy(entry => entry.Party).ThenBy(entry => entry.Player))
            if (packed.TryGetValue(party, out int team))
                lists[team].Add(player);
        return RoomTeams.Parse(string.Join(';', lists.Select(list => string.Join(',', list))));
    }
}
