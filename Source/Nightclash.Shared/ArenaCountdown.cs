namespace Nightclash.Shared;

/// <summary>
/// The countdown before every Arena round, in the middle of the screen: "ROUND 1" (or "MATCH POINT", "FINAL ROUND") over a big 3, 2, 1, then "FIGHT!". It is one of the
/// game's banners (the big centre-screen texts such as "YOU DIED"): the game data puts our animation in the place of one no banner
/// uses (ArenaBannersPatch), and the mod points a banner row at it for the length of an Arena match (BannerRepository).
/// </summary>
public static class ArenaCountdown
{
    /// <summary>
    /// Counted from this number, one second each.
    /// </summary>
    public const int Seconds = 3;

    /// <summary>
    /// The banner's animation: TextEffect_100 in menu/01_002_fe_notice.gfx, which no row of the game's banner table plays.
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
}
