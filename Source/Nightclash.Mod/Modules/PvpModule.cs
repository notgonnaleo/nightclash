using Nightclash.Mod.Models;

namespace Nightclash.Mod.Modules;

public static class PvpModule
{
    /// <summary>
    /// This applies the team types to the players based on the criteria we define at the upper-level.
    /// </summary>
    /// <param name="snapshot"></param>
    public static void Update(GameSnapshot snapshot)
    {
        List<Player> players = snapshot.Players;
        Player? local = snapshot.Local;

        if (local is null)
            return;

        // The direct Arena warp can carry the Roundtable team into the arena. A normal expedition sets the co-op team itself.
        bool directArena = local.IsInArena && MatchmakingModule.MatchedMode.IsArena();
        if (directArena && local.Team == TeamType.RoundtablePlayer)
            PlayerRepository.UpdateTeamType(local, TeamType.Coop);
        else if (local.Team != TeamType.Coop)
            return;

        if (PlayerRepository.UpdateRivalsToOnlyEnemies())
            Log.Info("pvp: rivals are now only enemies, they no longer get what is meant for allies");

        foreach (Player player in players)
        {
            if (player.IsLocalPlayer)
                continue; // never mark ourselves: Sites of Grace stop working
            if (player.IsBot && player.IsDead)
                continue; // its character may be gone

            TeamType? team = GetNewTeam(player, MatchTeams.IsTeammate(player), directArena, MatchTeams.GetRivalTeamType(player));
            if (team != null)
            {
                PlayerRepository.UpdateTeamType(player, team.Value);
                if (MatchTeams.IsRivalTeamType(team))
                    Log.Info($"pvp: slot {player.Slot} (steam {player.SteamId}) is now a rival");
            }

            if (IsRival(player, team) && !player.IsBot) // no bot is a Nightfarer with companions
            {
                int companions = UpdateCompanionsToRivals(player);
                if (companions > 0)
                    Log.Info($"pvp: {companions} character(s) of slot {player.Slot} (Executor's beast, Revenant's family) are now rivals");
            }
        }
    }

    /// <summary>
    /// Makes the companions of a rival (the Executor's beast, the Revenant's family) rivals too: the game counts them as friends
    /// of every player. Returns how many changed.
    /// </summary>
    private static int UpdateCompanionsToRivals(Player rival)
    {
        int changed = 0;
        TeamType team = MatchTeams.GetRivalTeamType(rival); // the rival's own: a bot of their team must not fight them
        foreach (Companion companion in CompanionRepository.GetCompanions(rival))
        {
            if (IsFriendOfEveryPlayer(companion.Team) && CompanionRepository.UpdateTeamType(companion, team))
            {
                changed++;
            }
        }
        return changed;
    }

    /// <summary>
    /// Whether a companion still has the team the game gave it. Any other team is one we already changed or do not understand,
    /// so it stays.
    /// </summary>
    internal static bool IsFriendOfEveryPlayer(TeamType companionTeam)
    {
        return companionTeam == TeamType.RoundtablePlayer || companionTeam == TeamType.SpiritSummon;
    }

    /// <summary>
    /// Whether another player is a rival: marked before, or just now (`newTeam`).
    /// </summary>
    internal static bool IsRival(Player player, TeamType? newTeam)
    {
        return MatchTeams.IsRivalTeamType(newTeam) || MatchTeams.IsRivalTeamType(player.Team);
    }

    /// <summary>
    /// The team another player gets: a rival's, or co-op for a teammate. Null = the team they have stays.
    /// `directArena`: the match warped the players into the arena, which can carry the Roundtable team there.
    /// `rivalTeam`: the team type of a rival (MatchTeams.GetRivalTeamType).
    /// </summary>
    internal static TeamType? GetNewTeam(Player player, bool isTeammate, bool directArena, TeamType rivalTeam = TeamType.Indiscriminate)
    {
        bool carriesRoundtableTeam = directArena && player.Team == TeamType.RoundtablePlayer;
        if (player.Team != TeamType.Coop && !carriesRoundtableTeam)
        {
            return null; // already a Rival, or something we do not understand: leave it alone
        }
        if (player.SteamId == 0)
        {
            return null; // just joined, not fully loaded yet: try again next tick
        }
        if (isTeammate)
        {
            return carriesRoundtableTeam ? TeamType.Coop : null;
        }
        return rivalTeam;
    }
}