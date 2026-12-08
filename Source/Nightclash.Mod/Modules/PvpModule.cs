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

        // Only in an expedition, where the local player is Coop. At the Roundtable (or loading) we touch nothing.
        if (local is null || local.Team != TeamType.Coop)
            return;

        foreach (Player player in players)
        {
            if (player.IsLocalPlayer)
                continue; // never mark ourselves: Sites of Grace stop working

            if (player.Team != TeamType.Coop)
                continue; // already a Rival, or something we do not understand: leave it alone

            if (player.SteamId == 0)
                continue; // just joined, not fully loaded yet: try again next tick

            PlayerRepository.SetTeam(exeBase, player, TeamType.Indiscriminate);
            Log.Info($"pvp: slot {player.Slot} (steam {player.SteamId}) is now a rival");
        }
    }
}