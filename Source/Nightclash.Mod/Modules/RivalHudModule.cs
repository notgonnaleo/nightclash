using Nightclash.Mod.Models;

namespace Nightclash.Mod.Modules;

/// <summary>
/// In a match from one of our cards a rival must not look like an ally: it is not on the world map, the compass, the party
/// bar or with a name over its head, and the markers it places are not shown (HudRepository). Its name stays over the
/// enemy HP bar the game shows on lock-on or a hit. The "Ally is showing location" toasts (another player placed or moved
/// a marker) are off too. Everywhere else (the Roundtable, a normal expedition) the HUD is vanilla.
/// A rival is any other player not on the local player's team.
/// </summary>
public static class RivalHudModule
{
    /// <summary>
    /// The game's "Ally is showing location" / "Ally is also showing location" toasts: their toast rows and own texts (game 1.03.3).
    /// </summary>
    static readonly (uint Row, int VanillaText)[] AllyMarkerToasts = [(6120, 337750), (6130, 337720)];

    static bool? allyMarkerToastsOff; // what was last asked of the game, null = not yet

    public static void Update(GameSnapshot session)
    {
        List<Player> players = session.Players;
        LocalPlayer? local = session.Local;
        if (local is null)
            return; // title screen or loading: keep the last state

        HudRepository.InstallHudHooks();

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
        HudRepository.UpdateHiddenPlayers(hide, [.. handles], [.. mapIds]);
        UpdateAllyMarkerToasts(off: hide);
    }

    /// <summary>
    /// The "Ally is showing location" toasts (another player placed or moved a marker): off while rivals are hidden.
    /// </summary>
    static void UpdateAllyMarkerToasts(bool off)
    {
        if (allyMarkerToastsOff == off)
            return;

        bool found = false;
        foreach ((uint row, int vanillaText) in AllyMarkerToasts)
            found |= ToastRepository.UpdateToastShown(row, vanillaText, shown: !off);
        if (found)
            Log.Info($"[RIVAL-HUD] \"Ally is showing location\" toasts {(off ? "off" : "on")}");
        else if (allyMarkerToastsOff is null)
            Log.Error("[RIVAL-HUD] toast param not found: the \"Ally is showing location\" toasts stay");
        allyMarkerToastsOff = off;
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
