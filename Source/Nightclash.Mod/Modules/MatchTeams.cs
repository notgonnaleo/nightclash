using Nightclash.Mod.Models;

namespace Nightclash.Mod.Modules;

/// <summary>
/// Who is with the local player and who is against them. The teams come from the custom match room, the same in every game
/// (MatchmakingModule.Teams); without them, in a queue's match or an expedition the player started, everyone is alone.
/// Every rule of a match asks here, so that no two of them ever disagree.
/// </summary>
public static class MatchTeams
{
    /// <summary>
    /// The local player's team and their place in it (0 = the first), null without teams.
    /// </summary>
    public static (int Team, int Place)? Own => GetTeam(MatchmakingModule.Teams, CustomRoomModule.OwnId);

    /// <summary>
    /// How many players the match began with, null when no list of them says it.
    /// </summary>
    public static int? PlayerCount => MatchmakingModule.Teams?.Players.Count();

    /// <summary>
    /// The local player's place in the list of the match's players (0 = the first) and how many there are, null without the list.
    /// The same in every game: in a Free-for-All it gives each player their own spot.
    /// </summary>
    public static (int Place, int Count)? OwnPlace => GetPlace(MatchmakingModule.Teams, CustomRoomModule.OwnId);

    public static bool IsTeammate(Player player) => IsTeammate(player, MatchmakingModule.Teams, CustomRoomModule.OwnId);

    public static bool IsTeammate(ulong player) => AreTeammates(player, CustomRoomModule.OwnId);

    public static bool AreTeammates(ulong player, ulong other)
    {
        int? team = MatchmakingModule.Teams?.TeamOf(player);
        return team != null && team == MatchmakingModule.Teams?.TeamOf(other);
    }

    /// <summary>
    /// The team type the game has to give a rival, so that everybody of another side can hurt them.
    /// </summary>
    public static TeamType GetRivalTeamType(Player rival)
    {
        return BotsModule.PlaysBots ? GetRivalTeamType(rival.SteamId, MatchmakingModule.Teams, CustomRoomModule.OwnId) : TeamType.Indiscriminate;
    }

    /// <summary>
    /// Whether this is a team type of our rivals. Nobody else in an expedition has one of them.
    /// </summary>
    public static bool IsRivalTeamType(TeamType? team) => team is TeamType.Indiscriminate or TeamType.FirstBotTeam or TeamType.SecondBotTeam;

    /// <summary>
    /// With teams, a player whose Steam id is not loaded yet is neither: one wrong moment as a rival would stay.
    /// </summary>
    public static bool IsRival(Player player) => IsRival(player, MatchmakingModule.Teams, CustomRoomModule.OwnId);

    /// <summary>
    /// The same number for every player of a team, another one for each other team or player alone.
    /// </summary>
    public static ulong SideOf(Player player) => SideOf(player, MatchmakingModule.Teams, CustomRoomModule.OwnId);

    /// <summary>
    /// Console `changeteam`: makes another player a teammate or a rival, in this game only and until the match ends. `asTeammate`
    /// null = the opposite of what they are now, `slot` null = the first other player. The answer to print.
    /// </summary>
    public static string ChangeTeam(GameSnapshot snapshot, bool? asTeammate, int? slot)
    {
        if (!MatchmakingModule.InMatch || snapshot.Local == null || snapshot.Local.IsPlayerAtRoundtable)
        {
            return "Not in a match.";
        }

        Player? player = snapshot.Players.FirstOrDefault(other => !other.IsLocalPlayer && (slot == null || other.Slot == slot));
        if (player == null)
        {
            return "No other player there. The slots: status";
        }
        if (player.SteamId == 0)
        {
            return $"Slot {player.Slot} is still loading. Try again.";
        }

        bool becomesTeammate = asTeammate ?? !IsTeammate(player);
        ulong ownId = CustomRoomModule.OwnId;
        IEnumerable<ulong> playerIds = snapshot.Players.Select(other => other.IsLocalPlayer ? ownId : other.SteamId).Where(id => id != 0);
        MatchmakingModule.UpdateTeams(GetChangedTeams(MatchmakingModule.Teams, playerIds, ownId, player.SteamId, becomesTeammate));
        if (becomesTeammate && IsRivalTeamType(player.Team))
        {
            PlayerRepository.UpdateTeamType(player, TeamType.Coop); // PvpModule marks a rival, but never takes the mark back
        }

        Log.Info($"[CONSOLE] slot {player.Slot} (steam {player.SteamId}) is now a {(becomesTeammate ? "teammate" : "rival")}");
        return $"Slot {player.Slot} is now a {(becomesTeammate ? "teammate" : "rival")} in this game. Type it in the other game too.";
    }

    // The same questions with the teams and the local player's Steam id given: all the rules are here.

    internal static (int Team, int Place)? GetTeam(RoomTeams? teams, ulong ownId)
    {
        int? team = teams?.TeamOf(ownId);
        if (teams == null || team == null)
        {
            return null;
        }
        return (team.Value, teams.Team(team.Value).ToList().IndexOf(ownId));
    }

    /// <summary>
    /// In the game that plays the bots: Indiscriminate, which is an enemy of its own kind too. A bot must not fight its own team, the
    /// players in it included: each team with a bot gets a type that is its own friend. There are two of those.
    /// </summary>
    internal static TeamType GetRivalTeamType(ulong rival, RoomTeams? teams, ulong ownId)
    {
        int? team = teams?.TeamOf(rival);
        if (teams == null || team == null || !IsTeamWithBots(teams, team.Value))
        {
            return TeamType.Indiscriminate;
        }

        List<int> botTeams = [.. teams.Players.Select(player => teams.TeamOf(player)!.Value).Distinct()
            .Where(number => number != teams.TeamOf(ownId) && IsTeamWithBots(teams, number))];
        return botTeams.IndexOf(team.Value) switch
        {
            0 => TeamType.FirstBotTeam,
            1 => TeamType.SecondBotTeam,
            _ => TeamType.Indiscriminate,
        };
    }

    /// <summary>
    /// Two or more, at least one of them a bot.
    /// </summary>
    private static bool IsTeamWithBots(RoomTeams teams, int team)
    {
        return teams.Team(team).Count >= 2 && teams.Team(team).Any(BotIds.IsBot);
    }

    internal static (int Place, int Count)? GetPlace(RoomTeams? teams, ulong ownId)
    {
        if (teams == null)
        {
            return null;
        }
        List<ulong> players = [.. teams.Players];
        int place = players.IndexOf(ownId);
        return place < 0 ? null : (place, players.Count);
    }

    /// <summary>
    /// The match's teams with one player moved to the local player's team, or to a new one alone. Without teams everyone begins alone.
    /// </summary>
    internal static RoomTeams GetChangedTeams(RoomTeams? teams, IEnumerable<ulong> playerIds, ulong ownId, ulong playerId, bool becomesTeammate)
    {
        string current = teams != null ? teams.ToString() : string.Join(';', playerIds);
        RoomTeams changed = RoomTeams.Parse(current); // a copy: the list in use stays whole while this one changes
        int? ownTeam = changed.TeamOf(ownId);
        if (!becomesTeammate)
        {
            changed.MoveToNewTeam(playerId);
        }
        else if (ownTeam != null)
        {
            changed.Move(playerId, ownTeam.Value, places: int.MaxValue, swap: false);
        }
        return changed;
    }

    internal static bool IsTeammate(Player player, RoomTeams? teams, ulong ownId)
    {
        int? ownTeam = GetTeam(teams, ownId)?.Team;
        return !player.IsLocalPlayer && ownTeam != null && teams?.TeamOf(player.SteamId) == ownTeam;
    }

    internal static bool IsRival(Player player, RoomTeams? teams, ulong ownId)
    {
        return !player.IsLocalPlayer && !IsTeammate(player, teams, ownId) && (teams == null || player.SteamId != 0);
    }

    internal static ulong SideOf(Player player, RoomTeams? teams, ulong ownId)
    {
        int? team = player.IsLocalPlayer ? GetTeam(teams, ownId)?.Team : teams?.TeamOf(player.SteamId);
        return team != null ? (ulong)team.Value : player.SessionId; // a session id is never this small
    }
}
