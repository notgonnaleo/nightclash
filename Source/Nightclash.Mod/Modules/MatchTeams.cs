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

    /// <summary>
    /// With teams, a player whose Steam id is not loaded yet is neither: one wrong moment as a rival would stay.
    /// </summary>
    public static bool IsRival(Player player) => IsRival(player, MatchmakingModule.Teams, CustomRoomModule.OwnId);

    /// <summary>
    /// The same number for every player of a team, another one for each other team or player alone.
    /// </summary>
    public static ulong SideOf(Player player) => SideOf(player, MatchmakingModule.Teams, CustomRoomModule.OwnId);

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
