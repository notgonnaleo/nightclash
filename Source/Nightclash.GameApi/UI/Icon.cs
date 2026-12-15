namespace Nightclash.GameApi.UI;

/// <summary>
/// One of the game's own menu pictures ("MENU_MenuIcon_41000" is number 41000). Only the ones of the common menu textures are
/// always in memory (re/GFX_UI.md §11); a Picture with another one stays hidden.
/// </summary>
public sealed record Icon(int Number)
{
    const int FirstHeroPortrait = 41000, FirstHeroEmblem = 41600, HeroStep = 10;

    /// <summary>
    /// The painted portrait of a Nightfarer. The number is the game's (HeroParam): 1 Wylder, 2 Guardian, 3 Ironeye, 4 Duchess,
    /// 5 Raider, 6 Revenant, 7 Recluse, 8 Executor. 9 and 10 are in the DLC's textures.
    /// </summary>
    public static Icon HeroPortrait(int hero) => new(FirstHeroPortrait + (hero - 1) * HeroStep);

    /// <summary>
    /// The round emblem of a Nightfarer, numbered like HeroPortrait.
    /// </summary>
    public static Icon HeroEmblem(int hero) => new(FirstHeroEmblem + (hero - 1) * HeroStep);
}
