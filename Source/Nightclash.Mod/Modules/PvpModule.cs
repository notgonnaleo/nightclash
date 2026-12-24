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

            TeamType? team = GetNewTeam(player, MatchTeams.IsTeammate(player), directArena);
            if (team == null)
                continue;

            PlayerRepository.UpdateTeamType(player, team.Value);
            if (team == TeamType.Indiscriminate)
                Log.Info($"pvp: slot {player.Slot} (steam {player.SteamId}) is now a rival");
        }
    }

    /// <summary>
    /// The team another player gets: a rival's, or co-op for a teammate. Null = the team they have stays.
    /// `directArena`: the match warped the players into the arena, which can carry the Roundtable team there.
    /// </summary>
    internal static TeamType? GetNewTeam(Player player, bool isTeammate, bool directArena)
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
        return TeamType.Indiscriminate;
    }
}