namespace Nightclash.Shared;

/// <summary>
/// The score between two Arena rounds: "Leo   1 - 0   Sam", big, on black. The game's own black screen covers every text, so this is
/// one of the game's banners with a black background of its own (UI/Banners/round-score.json), as ArenaCountdown is. The mod writes the three
/// texts over placeholders in the game's memory just before it shows them.
/// </summary>
public static class ArenaScoreScreen
{
    /// <summary>
    /// How long the score covers the scene. The animation is a little longer, so the game's black screen is there before it ends.
    /// </summary>
    public const int ShownMs = 3900;

    /// <summary>
    /// The banner's animation, which the file takes the place of: TextEffect_6 in menu/01_002_fe_notice.gfx, which no row of the game's banner table plays.
    /// </summary>
    public const int Style = 6;

    /// <summary>
    /// The banner row the mod borrows during an Arena match (FeTextEffectParam): the game's "VICTORY ACHIEVED", never shown there.
    /// </summary>
    public const int BannerRow = 1070;

    /// <summary>
    /// The placeholders in CL_MenuText_dlc01: the local side's name, the score and the rivals' name, each PlaceholderLength long.
    /// </summary>
    public const int LocalNameTextId = 99100142;
    public const int ScoreTextId = 99100143;
    public const int RivalNameTextId = 99100144;
    public const int PlaceholderLength = 40;

    /// <summary>
    /// The sound of the game's "OBJECTIVE ACHIEVED" banner: it hits as the score comes up and is gone when the screen is black again.
    /// </summary>
    public const int SoundId = 600000001;
}
