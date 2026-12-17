namespace Nightclash.Mod.Models;

/// <summary>
/// Who plays with whom in a custom match: teams 0, 1, ... with their players, in the order they came. Only the owner's game
/// changes it; the others read it from the lobby.
/// </summary>
public sealed class RoomTeams
{
    readonly List<List<ulong>> teams = [];

    public IEnumerable<ulong> Players => teams.SelectMany(team => team);
    internal IEnumerable<ulong> Humans => Players.Where(id => !RoomBot.IsBot(id));
    internal IEnumerable<ulong> Bots => Players.Where(RoomBot.IsBot);

    // Seat humans first. Keep their explicit team selections and rebuild reservations
    // only when membership or team limits change. Bot numbers stay contiguous.
    internal void Seat(IReadOnlyCollection<ulong> humans, RoomMode mode, int size, bool fill)
    {
        int places = mode.PlacesIn(size);
        int count = fill ? Math.Max(0, size - humans.Count) : 0;
        if (teams.Count == mode.TeamCount && teams.All(team => team.Count <= places) &&
            Humans.Count() == humans.Count && humans.All(Has) && Bots.Count() == count)
            return;

        Update(humans, mode.TeamCount, places);
        if (count > 0)
            Update([.. humans, .. Enumerable.Range(1, count).Select(i => (ulong)i)], mode.TeamCount, places);
    }

    internal bool CanJoin(int team, int places) =>
        team >= 0 && team < teams.Count && (HasPlace(team, places) || Team(team).Any(RoomBot.IsBot));

    internal bool ValidForStart(RoomMode mode, int size, ulong owner)
    {
        if (size is < RoomMode.MinPlayers or > RoomMode.MaxPlayers || teams.Count != mode.TeamCount ||
            !Humans.Contains(owner) || teams.Count(t => t.Count != 0) < 2 ||
            teams.Any(t => t.Count > mode.PlacesIn(size)))
            return false;
        int count = Players.Count();
        return count <= size && Players.Distinct().Count() == count &&
            (!Bots.Any() || (count == size && Bots.Order().SequenceEqual(
                Enumerable.Range(1, Bots.Count()).Select(i => (ulong)i))));
    }

    public bool Has(ulong player) => TeamOf(player) is not null;
    public bool HasPlace(int team, int places) => Team(team).Count < places;
    public IReadOnlyList<ulong> Team(int team) => team < teams.Count ? teams[team] : [];

    public int? TeamOf(ulong player)
    {
        int team = teams.FindIndex(players => players.Contains(player));
        return team < 0 ? null : team;
    }

    /// <summary>
    /// Takes out the players who are gone and gives a place in the team with fewer players to each new one, and to who lost
    /// theirs because there are fewer teams or places now. A player for whom there is none stays out.
    /// </summary>
    public void Update(IReadOnlyCollection<ulong> present, int teamCount, int places)
    {
        foreach (List<ulong> team in teams)
            team.RemoveAll(player => !present.Contains(player));
        while (teams.Count < teamCount)
            teams.Add([]);

        teams.RemoveRange(teamCount, teams.Count - teamCount);
        foreach (List<ulong> team in teams.Where(team => team.Count > places))
            team.RemoveRange(places, team.Count - places);

        foreach (ulong player in present.Where(player => !Has(player)))
            if (NextPlace([.. teams.Select(team => team.Count)], places) is { } team)
                teams[team].Add(player);
    }

    /// <summary>
    /// Puts a player in another team. In a full one they change places with its last player when `swap` is set; otherwise nothing
    /// changes and the answer is false.
    /// </summary>
    public bool Move(ulong player, int team, int places, bool swap)
    {
        if (TeamOf(player) is not { } own || team < 0 || team >= teams.Count || team == own)
            return false;
        ulong other = teams[team].LastOrDefault(RoomBot.IsBot);
        if (other != 0 || !HasPlace(team, places))
        {
            if (other == 0 && !swap)
                return false;
            if (other == 0)
                other = teams[team][^1];
            teams[team].Remove(other);
            teams[own].Add(other);
        }
        teams[own].Remove(player);
        teams[team].Add(player);
        return true;
    }

    /// <summary>
    /// The places nobody took yet, for each team, as Update would give them to the players still to come.
    /// </summary>
    public int[] OpenPlaces(int teamCount, int places, int roomSize)
    {
        int[] counts = [.. Enumerable.Range(0, teamCount).Select(team => Team(team).Count)];
        int[] open = new int[teamCount];
        for (int free = roomSize - counts.Sum(); free > 0 && NextPlace(counts, places) is { } team; free--)
        {
            counts[team]++;
            open[team]++;
        }
        return open;
    }

    static int? NextPlace(int[] counts, int places)
    {
        int team = Array.IndexOf(counts, counts.Min());
        return counts[team] < places ? team : null;
    }

    /// <summary>
    /// The lobby data value: "id,id;id" (team A; team B; ...).
    /// </summary>
    public override string ToString() => string.Join(';', teams.Select(team => string.Join(',', team)));

    public static RoomTeams Parse(string text)
    {
        var parsed = new RoomTeams();
        parsed.teams.AddRange(text.Split(';').Select(team => ParseIds(team).ToList()));
        return parsed;
    }

    /// <summary>
    /// Steam ids of a "id,id" lobby data value; anything else in it is left out.
    /// </summary>
    public static IEnumerable<ulong> ParseIds(string text) =>
        text.Split(',').Select(id => ulong.TryParse(id, out ulong player) ? player : 0).Where(player => player != 0);
}
