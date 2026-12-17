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
    public static (int Team, int Place)? Own
    {
        get
        {
            ulong own = CustomRoomModule.OwnId;
            return MatchmakingModule.Teams is { } teams && teams.TeamOf(own) is { } team
                ? (team, teams.Team(team).ToList().IndexOf(own))
                : null;
        }
    }

    /// <summary>
    /// How many players the match began with, null when no list of them says it.
    /// </summary>
    public static int? PlayerCount => MatchmakingModule.Teams?.Players.Count();

    /// <summary>
    /// The local player's place in the list of the match's players (0 = the first) and how many there are, null without the list.
    /// The same in every game: in a Free-for-All it gives each player their own spot.
    /// </summary>
    public static (int Place, int Count)? OwnPlace
    {
        get
        {
            if (MatchmakingModule.Teams is not { } teams)
                return null;
            List<ulong> players = [.. teams.Players];
            int place = players.IndexOf(CustomRoomModule.OwnId);
            return place < 0 ? null : (place, players.Count);
        }
    }
    internal static ulong Participant(Player player) =>
        player.IsLocalPlayer || player.SteamId != 0 ? player.SteamId :
        MatchmakingModule.Bots?.Participant(player.Slot, player.SessionId) ?? 0;

    public static bool IsTeammate(Player player) =>
        !player.IsLocalPlayer && Own is { } own && MatchmakingModule.Teams?.TeamOf(Participant(player)) == own.Team;

    /// <summary>
    /// With teams, a player whose Steam id is not loaded yet is neither: one wrong moment as a rival would stay.
    /// </summary>
    public static bool IsRival(Player player) =>
        !player.IsLocalPlayer && !IsTeammate(player) && (MatchmakingModule.Teams is null || Participant(player) != 0);

    /// <summary>
    /// The same number for every player of a team, another one for each other team or player alone.
    /// </summary>
    public static ulong SideOf(Player player)
    {
        int? team = player.IsLocalPlayer ? Own?.Team : MatchmakingModule.Teams?.TeamOf(Participant(player));
        return team is { } number ? (ulong)number : player.SessionId; // a session id is never this small
    }
}
