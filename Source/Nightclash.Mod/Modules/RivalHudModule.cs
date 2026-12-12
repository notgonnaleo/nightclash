using Nightclash.Mod.Game;
using Nightclash.Mod.Models;
using Nightclash.Mod.Repositories;
using Nightclash.Mod.Services;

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
    /// <summary>
    /// UserDispLogParam rows of the "Ally is showing location" / "Ally is also showing location" toasts and their vanilla texts.
    /// A negative text id makes the game skip the toast. Row 6100 (known text) tells the param apart from the others.
    /// </summary>
    const uint KnownRow = 6100;
    const int KnownRowText = 337740;
    static readonly (uint Row, int VanillaText)[] AllyMarkerToasts = [(6120, 337750), (6130, 337720)];
    const int NoText = -1;

    static int toastParamIndex = -2; // -2 = not looked for yet, -1 = not found
    static bool? toastsOff;

    public static void Update(nint exeBase, List<Player> players)
    {
        Player? local = players.FirstOrDefault(p => p.IsLocalPlayer);
        if (local is null)
            return; // title screen or loading: keep the last state

        RivalHudService.Install(exeBase);

        bool hide = !local.IsPlayerAtRoundtable && MatchModeModule.Current != MatchMode.None;
        var handles = new List<ulong>();
        var mapIds = new List<ushort>();
        ushort localMapId = MapId(exeBase, local);
        foreach (Player player in players)
        {
            if (player.IsLocalPlayer || player.Team == local.Team)
                continue;

            handles.Add(player.Handle);
            ushort mapId = MapId(exeBase, player);
            if (mapId != 0 && mapId != ushort.MaxValue && mapId != localMapId && !mapIds.Contains(mapId))
                mapIds.Add(mapId);
        }
        RivalHudService.SetRivals(hide, [.. handles], [.. mapIds]);
        SetAllyMarkerToasts(exeBase, off: hide);
    }

    /// <summary>
    /// The id a placed marker names its owner by, 0 when it does not read as one.
    /// </summary>
    static ushort MapId(nint exeBase, Player player)
    {
        try
        {
            uint id = GameMemory.Read<uint>(PlayerRepository.GetGameData(exeBase, player) + Offsets.PlayerGameData.MapId);
            return id <= ushort.MaxValue ? (ushort)id : (ushort)0;
        }
        catch (InvalidOperationException)
        {
            return 0; // its data is not loaded yet
        }
    }

    /// <summary>
    /// Off = the toast rows point at no text; on = their vanilla texts. A row holding anything else is left alone.
    /// </summary>
    static void SetAllyMarkerToasts(nint exeBase, bool off)
    {
        if (toastsOff == off)
            return;
        if (toastParamIndex == -2)
            toastParamIndex = ParamRepository.FindParamIndex(exeBase, KnownRow, KnownRowText);
        if (toastParamIndex < 0)
        {
            if (toastsOff is null)
                Log.Error("[RIVAL-HUD] toast param not found: the \"Ally is showing location\" toasts stay");
            toastsOff = off;
            return;
        }

        foreach ((uint row, int vanillaText) in AllyMarkerToasts)
        {
            nint address = ParamRepository.GetRow(exeBase, toastParamIndex, row);
            if (address == 0)
                continue;
            int text = GameMemory.Read<int>(address + Offsets.ToastRow.TextId);
            if (text == vanillaText || text == NoText)
                GameMemory.Write(address + Offsets.ToastRow.TextId, off ? NoText : vanillaText);
        }
        toastsOff = off;
        Log.Info($"[RIVAL-HUD] \"Ally is showing location\" toasts {(off ? "off" : "on")}");
    }
}
