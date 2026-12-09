using Nightclash.Mod.Models;
using Nightclash.Mod.Repositories;
using Nightclash.Shared.ModFlags;

namespace Nightclash.Mod.Modules;

/// <summary>
/// Knows which mode this expedition is. Our event 99101100 reads the expedition's target card in every game of the session
/// and keeps one GameFlags.MatchMode flag ON, so the host and the guests get the same answer without reading any menu.
/// </summary>
public static class MatchModeModule
{
    /// <summary>
    /// The mode of the last tick. Only meaningful in an expedition: at the Roundtable it can still show the last card.
    /// </summary>
    public static MatchMode Current { get; private set; } = MatchMode.None;

    public static void Update(nint exeBase, List<Player> players)
    {
        // Title screen or loading: no local player and the event flags are not there yet. Keep the last mode.
        if (!players.Any(p => p.IsLocalPlayer))
            return;

        // Direct Arena has no expedition card, so its queue supplies the mode.
        // Normal expeditions, including Battle Royale, get their mode from the card event.
        MatchMode mode = MatchmakingModule.MatchedMode != MatchMode.None ? MatchmakingModule.MatchedMode : ReadMode(exeBase);
        if (mode == Current)
            return;

        Log.Info($"[MATCH] mode {Current} -> {mode}");
        Current = mode;
    }

    static MatchMode ReadMode(nint exeBase)
    {
        if (EventFlagRepository.IsOn(exeBase, GameFlags.MatchMode.Arena))
            return MatchMode.Arena;
        if (EventFlagRepository.IsOn(exeBase, GameFlags.MatchMode.BattleRoyale))
            return MatchMode.BattleRoyale;
        if (EventFlagRepository.IsOn(exeBase, GameFlags.MatchMode.FreeForAll))
            return MatchMode.FreeForAll;
        return MatchMode.None;
    }
}
