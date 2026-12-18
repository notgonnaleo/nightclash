using Nightclash.GameApi.Repositories;
using Nightclash.GameApi.Models;

namespace Nightclash.Mod.Services;

public static class PlayerService
{
    /// <summary>
    /// The player with this Steam ID, or null when nobody has it. Our own player is found by its slot, because at the
    /// Roundtable the game leaves its Steam ID at 0.
    /// </summary>
    public static Player? GetPlayerBySteamId(ulong steamId) =>
        steamId == 0 ? null
        : steamId == SteamService.GetLocalInstanceSteamId() ? PlayerRepository.GetPlayer(0)
        : PlayerRepository.GetPlayerBySteamId(steamId);
}