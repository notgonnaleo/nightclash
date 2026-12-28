namespace Nightclash.Shared;

/// <summary>
/// The score between two rounds of a Free-for-All, on black: who won the round, and every player with their rounds, the same on every
/// screen. It takes the place of ArenaScoreScreen, which has room for two sides only: same banner row, same sound, same time, with an
/// animation of its own (UI/Banners/free-for-all-score.json).
/// </summary>
public static class FreeForAllScoreScreen
{
    /// <summary>
    /// The banner's animation, which the file takes the place of: TextEffect_9 in menu/01_002_fe_notice.gfx, which no row of the game's banner table plays.
    /// </summary>
    public const int Style = 9;

    /// <summary>
    /// The placeholders in CL_MenuText_dlc01, each PlaceholderLength long: who won the round, and two lines of players.
    /// </summary>
    public const int WinnerTextId = 99100145;
    public const int PlayersTextId = 99100146;
    public const int MorePlayersTextId = 99100147;
    public const int PlaceholderLength = 100;
}
