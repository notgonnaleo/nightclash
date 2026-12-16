namespace Nightclash.Shared;

/// <summary>
/// The K/D scoreboard in the pause menu's Status page (layout 02_070_status, SCOREBOARD.md §10): the text fields the game data adds to
/// each player row's Level clip (Nightclash.Tools StatusScoreboardPatch) and the mod writes in a match (Nightclash.GameApi
/// StatusScoreboardService). They sit in the Level clip because the game keeps that part of every row at hand.
/// They start empty, so outside a match the page looks as the game made it. Part names: letters and digits only.
/// </summary>
public static class StatusScoreboardLayout
{
    public const string FileName = "02_070_status";

    public const string KillsValue = "NcKills";
    public const string KillsLabel = "NcKillsLabel";
    public const string DeathsValue = "NcDeaths";
    public const string DeathsLabel = "NcDeathsLabel";
    /// <summary>Under the player's name, where the game shows a platform id: "You", "Eliminated".</summary>
    public const string Note = "NcNote";

    /// <summary>
    /// Where each field sits, in pixels from the Level clip, which the row places at 501, 18 (the player's name is at 185, 18):
    /// kills and deaths in two columns at the row's right end, the note under the name.
    /// </summary>
    public static readonly TextShape[] Fields =
    [
        new(KillsValue, -96, -8, 70, 32, 24, 0xFFE4E6EC, TextAlign.Center),
        new(KillsLabel, -96, 24, 70, 20, 13, 0xFF9AA3B8, TextAlign.Center),
        new(DeathsValue, -26, -8, 70, 32, 24, 0xFFE4E6EC, TextAlign.Center),
        new(DeathsLabel, -26, 24, 70, 20, 13, 0xFF9AA3B8, TextAlign.Center),
        new(Note, -314, 24, 200, 22, 14, 0xFF9FB6E6),
    ];
}
