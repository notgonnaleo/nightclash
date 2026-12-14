namespace Nightclash.Mod.Models;

/// <summary>
/// Who is on which side of a custom match room. Only the owner's game changes it; the others read it from the lobby.
/// </summary>
public sealed class RoomTeams
{
    readonly List<ulong> teamA = [], teamB = [];

    public IEnumerable<ulong> Players => teamA.Concat(teamB);
    public bool Has(ulong player) => teamA.Contains(player) || teamB.Contains(player);
    public bool InTeamB(ulong player) => teamB.Contains(player);
    public bool HasPlace(bool inTeamB, int teamSize) => Team(inTeamB).Count < teamSize;

    /// <summary>
    /// Takes out the players who are gone and gives each new one a place on the side with fewer players.
    /// A player without a place (more players than the mode takes) stays out.
    /// </summary>
    public void Update(IReadOnlyCollection<ulong> present, int teamSize)
    {
        teamA.RemoveAll(player => !present.Contains(player));
        teamB.RemoveAll(player => !present.Contains(player));
        foreach (ulong player in present.Where(player => !Has(player)))
        {
            List<ulong> team = teamB.Count < teamA.Count ? teamB : teamA;
            if (team.Count < teamSize)
                team.Add(player);
        }
    }

    /// <summary>
    /// Moves a player to the other side. On a full side they change places with its last player when `swap` is set; otherwise
    /// nothing changes and the answer is false.
    /// </summary>
    public bool ChangeSide(ulong player, int teamSize, bool swap)
    {
        if (!Has(player))
            return false;
        List<ulong> from = Team(InTeamB(player)), to = Team(!InTeamB(player));
        if (to.Count >= teamSize)
        {
            if (!swap)
                return false;
            ulong other = to[^1];
            to.Remove(other);
            from.Add(other);
        }
        from.Remove(player);
        to.Add(player);
        return true;
    }

    List<ulong> Team(bool inTeamB) => inTeamB ? teamB : teamA;

    /// <summary>
    /// The lobby data value: "id,id;id" (team A; team B).
    /// </summary>
    public override string ToString() => $"{string.Join(',', teamA)};{string.Join(',', teamB)}";

    public static RoomTeams Parse(string text)
    {
        var teams = new RoomTeams();
        string[] sides = text.Split(';');
        teams.teamA.AddRange(ParseIds(sides[0]));
        if (sides.Length > 1)
            teams.teamB.AddRange(ParseIds(sides[1]));
        return teams;
    }

    /// <summary>
    /// Steam ids of a "id,id" lobby data value; anything else in it is left out.
    /// </summary>
    public static IEnumerable<ulong> ParseIds(string text) =>
        text.Split(',').Select(id => ulong.TryParse(id, out ulong player) ? player : 0).Where(player => player != 0);
}
