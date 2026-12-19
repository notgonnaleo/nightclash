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
    static bool? fragmentToastApplied; // what was last asked of the game, null = not yet

    /// <summary>
    /// The game's "Memory fragment found" toast (its toast row and own text, game 1.03.3): an expedition of ours ends like a
    /// won or lost one, and the game hands out its reward.
    /// </summary>
    const uint MemoryFragmentToastRow = 12200;
    const int MemoryFragmentToastText = 337970;

    public static void Update(GameSnapshot session)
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
        UpdateMemoryFragmentToast(off: fragmentToastOff);

        if (mode == Current)
            return;

        Log.Info($"[MATCH] mode {Current} -> {mode}");
        Current = mode;
    }

    static void UpdateMemoryFragmentToast(bool off)
    {
        if (fragmentToastApplied == off)
            return;
        if (ToastRepository.UpdateToastShown(MemoryFragmentToastRow, MemoryFragmentToastText, shown: !off))
            Log.Info($"[TOAST] \"Memory fragment found\" {(off ? "off" : "on")}");
        else if (fragmentToastApplied is null)
            Log.Error("[TOAST] \"Memory fragment found\" row not found: that toast stays");
        fragmentToastApplied = off;
    }

    static MatchMode ReadMode()
    {
        bool? arena = EventFlagRepository.IsFlagOn(GameFlags.MatchMode.Arena);
        if (arena is null)
            return Current; // the flags cannot be read this tick (loading): keep the last mode
        if (arena == true)
            return MatchMode.Arena;
        if (EventFlagRepository.IsFlagOn(GameFlags.MatchMode.BattleRoyale) == true)
            return MatchMode.BattleRoyale;
        if (EventFlagRepository.IsFlagOn(GameFlags.MatchMode.FreeForAll) == true)
            return MatchMode.FreeForAll;
        return MatchMode.None;
    }
}
