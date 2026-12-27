namespace Nightclash.Shared;

/// <summary>
/// The countdown before every Arena round, in the middle of the screen: "ROUND 1" (or "MATCH POINT", "FINAL ROUND") over a big 3, 2, 1, then "FIGHT!". It is one of the
/// game's banners (the big centre-screen texts such as "YOU DIED"): the game data puts our animation in the place of one no banner
/// uses (UI/Banners/countdown.json), and the mod points a banner row at it for the length of an Arena match (BannerRepository).
/// </summary>
public static class ArenaCountdown
{
    /// <summary>
    /// Counted from this number, one second each.
    /// </summary>
    public const int Seconds = 3;

    /// <summary>
    /// The banner's animation, which the file takes the place of: TextEffect_100 in menu/01_002_fe_notice.gfx, which no row of the game's banner table plays.
    /// </summary>
    public const int Style = 100;

    /// <summary>
    /// The banner row the mod borrows during an Arena match (FeTextEffectParam): the game's "HEIR OF FIRE DESTROYED", never shown there.
    /// </summary>
    public const int BannerRow = 1080;

    /// <summary>
    /// "ROUND 1", "ROUND 2"...: text ids in CL_MenuText_dlc01, one per round, more than a match needs.
    /// </summary>
    public const int FirstRoundTextId = 99100120;
    public const int RoundTextCount = 20;

    /// <summary>
    /// "MATCH POINT": a side wins the match with this round. "FINAL ROUND": every side does.
    /// </summary>
    public const int MatchPointTextId = 99100140;
    public const int FinalRoundTextId = 99100141;

    /// <summary>
    /// The game's own menu sounds. With the title: a deep swell, or for "MATCH POINT" and "FINAL ROUND" the one of "The threat of Night
    /// emerges". A drum hit with each number, and the sound of the game's "COMMENCE" banner with "FIGHT!".
    /// </summary>
    public const int RoundSoundId = 600000000;
    public const int DecisiveRoundSoundId = 2220;
    public const int NumberSoundId = 900000020;
    public const int FightSoundId = 700000010;

    /// <summary>
    /// The "COMMENCE" sound swells before it hits: it starts this long before "FIGHT!", so the hit comes with the text.
    /// </summary>
    public const float FightSoundLeadSeconds = 0.3f;
}
