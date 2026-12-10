using Nightclash.Mod.Models;
using Nightclash.Mod.Repositories;

namespace Nightclash.Mod.Modules;

public static class PvpModule
{
    /// <summary>
    /// This applies the team types to the players based on the criteria we define at the upper-level.
    /// </summary>
    /// <param name="exeBase"></param>
    /// <param name="players"></param>
    public static void Update(nint exeBase, List<Player> players)
    {
        Player? local = players.FirstOrDefault(p => p.IsLocalPlayer);

        if (local is null)
            return;

        // The direct Arena warp can carry the Roundtable team into the arena. A normal expedition sets the co-op team itself.
        bool directArena = local.IsInArena && MatchmakingModule.MatchedMode == MatchMode.Arena;
        if (directArena && local.Team == TeamType.RoundtablePlayer)
            PlayerRepository.SetTeam(exeBase, local, TeamType.Coop);
        else if (local.Team != TeamType.Coop)
            return;

        foreach (Player player in players)
        {
            if (player.IsLocalPlayer)
                continue; // never mark ourselves: Sites of Grace stop working

            if (player.Team != TeamType.Coop && !(directArena && player.Team == TeamType.RoundtablePlayer))
                continue; // already a Rival, or something we do not understand: leave it alone

            if (player.SteamId == 0)
                continue; // just joined, not fully loaded yet: try again next tick

            PlayerRepository.SetTeam(exeBase, player, TeamType.Indiscriminate);
            Log.Info($"pvp: slot {player.Slot} (steam {player.SteamId}) is now a rival");
        }
    }
}