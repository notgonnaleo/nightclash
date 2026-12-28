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

    static bool matchToastsOff;
    static bool? matchToastsApplied; // what was last asked of the game, null = not yet
    static bool? arenaBannersApplied; // what was last asked of the game, null = not yet

    /// <summary>
    /// The game's toasts that are off in a match of ours (their toast rows and own texts, game 1.03.3):
    /// - "Memory fragment found": an expedition of ours ends like a won or lost one, and the game hands out its reward;
    /// - "Near death": the killfeed already says who went down, and the game's toast can still come up at the next round's start.
    /// </summary>
    static readonly (uint Row, int VanillaText, string Name)[] MatchToasts = [(12200, 337970, "Memory fragment found"), (5000, 337500, "Near death")];

    /// <summary>
    /// The game's banners that are off in an Arena match (their FeTextEffectParam rows, game 1.03.3):
    /// - "LEVEL LOST": shown to a player who died;
    /// - "DAY 1": shown when the expedition starts, over the first round's countdown.
    /// </summary>
    static readonly (uint Row, string Name)[] ArenaBanners = [(3108, "LEVEL LOST"), (4099, "DAY 1")];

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
            matchToastsOff = true;
        else if (session.Local is { IsPlayerAtRoundtable: false })
            matchToastsOff = false;
        UpdateMatchToasts(off: matchToastsOff);
        UpdateArenaBanners(off: mode.IsArena());

        if (mode == Current)
            return;

        Log.Info($"[MATCH] mode {Current} -> {mode}");
        Current = mode;
    }

    static void UpdateMatchToasts(bool off)
    {
        if (matchToastsApplied == off)
            return;
        foreach ((uint row, int vanillaText, string name) in MatchToasts)
        {
            if (ToastRepository.UpdateToastShown(row, vanillaText, shown: !off))
            {
                Log.Info($"[TOAST] \"{name}\" {(off ? "off" : "on")}");
            }
            else if (matchToastsApplied is null)
            {
                Log.Error($"[TOAST] \"{name}\" row not found: that toast stays");
            }
        }
        matchToastsApplied = off;
    }

    static void UpdateArenaBanners(bool off)
    {
        if (arenaBannersApplied == off)
            return;
        foreach ((uint row, string name) in ArenaBanners)
        {
            if (BannerRepository.UpdateBannerShown(row, shown: !off))
            {
                Log.Info($"[TOAST] \"{name}\" banner {(off ? "off" : "on")}");
            }
            else if (arenaBannersApplied is null)
            {
                Log.Error($"[TOAST] \"{name}\" banner row not found: that banner stays");
            }
        }
        arenaBannersApplied = off;
    }

    static MatchMode ReadMode()
    {
        bool? arena = EventFlagRepository.IsFlagOn(GameFlags.MatchMode.Arena);
        bool? battleRoyale = EventFlagRepository.IsFlagOn(GameFlags.MatchMode.BattleRoyale);
        bool? freeForAll = EventFlagRepository.IsFlagOn(GameFlags.MatchMode.FreeForAll);
        return GetMode(arena, battleRoyale, freeForAll, Current);
    }

    /// <summary>
    /// The mode the card's flags say. They cannot be read while loading (null): the last mode stays.
    /// </summary>
    internal static MatchMode GetMode(bool? arena, bool? battleRoyale, bool? freeForAll, MatchMode last)
    {
        if (arena == null)
        {
            return last;
        }
        if (arena == true)
        {
            return MatchMode.Arena;
        }
        if (battleRoyale == true)
        {
            return MatchMode.BattleRoyale;
        }
        return freeForAll == true ? MatchMode.FreeForAll : MatchMode.None;
    }
}
