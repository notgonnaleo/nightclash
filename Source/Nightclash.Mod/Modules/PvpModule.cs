using Nightclash.Mod.Models;

namespace Nightclash.Mod.Modules;

public static class PvpModule
{
    /// <summary>
    /// This applies the team types to the players based on the criteria we define at the upper-level.
    /// </summary>
    /// <param name="session"></param>
    public static void Update(Session session)
    {
        List<Player> players = session.Players;
        LocalPlayer? local = session.Local;

        if (local is null)
            return;

        // The direct Arena warp can carry the Roundtable team into the arena. A normal expedition sets the co-op team itself.
        bool directArena = local.IsInArena && MatchmakingModule.MatchedMode == MatchMode.Arena;
        if (directArena && local.Team == TeamType.RoundtablePlayer)
            local.SetTeam(TeamType.Coop);
        else if (local.Team != TeamType.Coop)
            return;

        foreach (Player player in players)
        {
            if (player.IsLocalPlayer)
                continue; // never mark ourselves: Sites of Grace stop working

            // Arena bots share a simulation. Give the opposing side a native
            // hostile faction so local co-op actors can fight them directly.
            // Never assign the enemy faction in expeditions (night progression).
            if (local.IsInArena && RoomBot.IsBot(MatchTeams.Participant(player)))
            {
                TeamType side = MatchTeams.IsTeammate(player) ? TeamType.Coop : TeamType.Enemy;
                if (player.Team != side)
                    player.SetTeam(side);
                continue;
            }

            if (player.Team != TeamType.Coop && !(directArena && player.Team == TeamType.RoundtablePlayer))
                continue; // already a Rival, or something we do not understand: leave it alone

            if (MatchTeams.Participant(player) == 0)
                continue; // just joined, not fully loaded yet: try again next tick

            if (MatchTeams.IsTeammate(player))
            {
                if (player.Team != TeamType.Coop)
                    player.SetTeam(TeamType.Coop); // the Roundtable team carried by a direct Arena warp
                continue;
            }

            player.SetTeam(TeamType.Indiscriminate);
            Log.Info($"pvp: slot {player.Slot} (participant {MatchTeams.Participant(player)}) is now a rival");
        }
    }
}