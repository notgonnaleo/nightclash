namespace Nightclash.Shared;

/// <summary>
/// The match clock on the combat screen (layout 01_000_fe, the game's HUD): the text fields the game data adds to it
/// (Nightclash.Tools HudTimerPatch) and the mod writes in a match (Nightclash.GameApi HudTimerRepository). They start empty, so
/// outside a match the HUD looks as the game made it. Every line has a second field in red at the same place, for the overtime and the
/// deathmatch: only one of the two holds a text. Part names: letters and digits only.
/// </summary>
public static class HudTimerLayout
{
    public const string FileName = "01_000_fe";

    // The Arena: in the middle, at the top (the Arena shows no compass there).
    public const string CenterTitle = "NcTimerCenterTitle";
    public const string CenterTime = "NcTimerCenterTime";
    public const string CenterTitleRed = "NcTimerCenterTitleRed";
    public const string CenterTimeRed = "NcTimerCenterTimeRed";

    // Battle Royale: in the top right corner, under the runes.
    public const string CornerTitle = "NcTimerCornerTitle";
    public const string CornerTime = "NcTimerCornerTime";
    public const string CornerTitleRed = "NcTimerCornerTitleRed";
    public const string CornerTimeRed = "NcTimerCornerTimeRed";

    private const uint TitleColor = 0xFFE4E6EC;
    private const uint TimeColor = 0xFFF4EEDD;
    private const uint Red = 0xFFE8574A;

    /// <summary>
    /// Where each field sits, in pixels of the 1920x1080 stage.
    /// </summary>
    public static readonly TextShape[] Fields =
    [
        new(CenterTitle, 760, 28, 400, 32, 22, TitleColor, TextAlign.Center),
        new(CenterTime, 760, 56, 400, 58, 42, TimeColor, TextAlign.Center),
        new(CenterTitleRed, 760, 28, 400, 32, 22, Red, TextAlign.Center),
        new(CenterTimeRed, 760, 56, 400, 58, 42, Red, TextAlign.Center),
        new(CornerTitle, 1460, 104, 400, 30, 20, TitleColor, TextAlign.Right),
        new(CornerTime, 1460, 130, 400, 46, 32, TimeColor, TextAlign.Right),
        new(CornerTitleRed, 1460, 104, 400, 30, 20, Red, TextAlign.Right),
        new(CornerTimeRed, 1460, 130, 400, 46, 32, Red, TextAlign.Right),
    ];
}
