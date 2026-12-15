using Nightclash.Mod.Models;

namespace Nightclash.Mod.Modules;

/// <summary>
/// In a match from one of our cards a rival must not look like an ally: it is not on the world map, the compass, the party
/// bar or with a name over its head, and the markers it places are not shown (RivalHudService). Its name stays over the
/// enemy HP bar the game shows on lock-on or a hit. The "Ally is showing location" toasts (another player placed or moved
/// a marker) are off too. Everywhere else (the Roundtable, a normal expedition) the HUD is vanilla.
/// A rival is any other player not on the local player's team.
/// </summary>
public static class RivalHudModule
{
    public static void Update(Session session)
    {
        List<Player> players = session.Players;
        LocalPlayer? local = session.Local;
        if (local is null)
            return; // title screen or loading: keep the last state

        RivalHudService.Install();

        bool hide = !local.IsPlayerAtRoundtable && MatchModeModule.Current != MatchMode.None;
        var handles = new List<ulong>();
        var mapIds = new List<ushort>();
        ushort localMapId = MapId(local);
        foreach (Player player in players)
        {
            if (player.IsLocalPlayer || player.Team == local.Team)
                continue;

            handles.Add(player.Handle);
            ushort mapId = MapId(player);
            if (mapId != 0 && mapId != ushort.MaxValue && mapId != localMapId && !mapIds.Contains(mapId))
                mapIds.Add(mapId);
        }
        RivalHudService.SetRivals(hide, [.. handles], [.. mapIds]);
        RivalHudService.SetAllyMarkerToasts(off: hide);
    }

    /// <summary>
    /// The id a placed marker names its owner by, 0 when it does not read as one.
    /// </summary>
    static ushort MapId(Player player)
    {
        try
        {
            uint id = player.GetData().MarkerOwnerId;
            return id <= ushort.MaxValue ? (ushort)id : (ushort)0;
        }
        catch (InvalidOperationException)
        {
            return 0; // its data is not loaded yet
        }
    }
}
