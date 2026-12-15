using Nightclash.Mod.Models;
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

    static bool fragmentToastOff;

    public static void Update(Session session)
    {
        List<Player> players = session.Players;
        // Title screen or loading: no local player and the event flags are not there yet. Keep the last mode.
        if (!players.Any(p => p.IsLocalPlayer))
            return;

        // A match of ours may depart without a card, so the matchmaking says its mode.
        // An expedition the player started alone gets it from the card event.
        MatchMode mode = MatchmakingModule.MatchedMode != MatchMode.None ? MatchmakingModule.MatchedMode : ReadMode();

        // Off from a match of ours until the player is in an expedition of the game's own: the toast comes back at the Roundtable.
        if (mode != MatchMode.None)
            fragmentToastOff = true;
        else if (session.Local is { IsPlayerAtRoundtable: false })
            fragmentToastOff = false;
        GameToastsService.SetMemoryFragmentToast(off: fragmentToastOff);

        if (mode == Current)
            return;

        Log.Info($"[MATCH] mode {Current} -> {mode}");
        Current = mode;
    }

    static MatchMode ReadMode()
    {
        if (EventFlagRepository.IsOn(GameFlags.MatchMode.Arena))
            return MatchMode.Arena;
        if (EventFlagRepository.IsOn(GameFlags.MatchMode.BattleRoyale))
            return MatchMode.BattleRoyale;
        if (EventFlagRepository.IsOn(GameFlags.MatchMode.FreeForAll))
            return MatchMode.FreeForAll;
        return MatchMode.None;
    }
}
