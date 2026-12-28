using Nightclash.Mod.Models;

namespace Nightclash.Mod.Modules;

/// <summary>
/// The match clock on the combat screen: the Arena's round, score and time left in the middle, Battle Royale's day and match time (the
/// circle's time in the deathmatch) in the corner. Nothing at the Roundtable and in a normal expedition.
/// </summary>
public static class HudTimerModule
{
    public static void Update(GameSnapshot snapshot)
    {
        HudTimer? timer = null;
        if (snapshot.Local != null && !snapshot.Local.IsPlayerAtRoundtable)
        {
            if (MatchModeModule.Current.IsArena())
            {
                timer = ArenaRoundModule.GetHudTimer();
            }
            else if (MatchModeModule.Current == MatchMode.BattleRoyale)
            {
                timer = BattleRoyaleModule.GetHudTimer();
            }
        }
        HudTimerRepository.UpdateHudTimer(timer);
    }

    /// <summary>
    /// Seconds as minutes and seconds: 107 is "1:47".
    /// </summary>
    internal static string GetTimeText(long seconds)
    {
        return $"{seconds / 60}:{seconds % 60:00}";
    }
}
