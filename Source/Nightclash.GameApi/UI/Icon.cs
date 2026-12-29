using Nightclash.GameApi.Models;

namespace Nightclash.GameApi.UI;

/// <summary>
/// One of the game's own menu pictures ("MENU_MenuIcon_41000" is number 41000). Only the ones of the common menu textures are
/// always in memory (re/GFX_UI.md §11); a Picture with another one stays hidden.
/// </summary>
public sealed record Icon(int Number)
{
    const int FirstHeroPortrait = 41000, FirstHeroEmblem = 41600, HeroStep = 10;

    /// <summary>
    /// The scroll and quill next to the title of the game's Result screen.
    /// </summary>
    public static readonly Icon Result = new(40907);

    /// <summary>
    /// The painted portrait of a Nightfarer. The Scholar's and the Undertaker's are in the DLC's textures.
    /// </summary>
    public static Icon HeroPortrait(Hero hero) => new(FirstHeroPortrait + ((int)hero - 1) * HeroStep);

    /// <summary>
    /// The round emblem of a Nightfarer. The same two are in the DLC's textures.
    /// </summary>
    public static Icon HeroEmblem(Hero hero) => new(FirstHeroEmblem + ((int)hero - 1) * HeroStep);
}
