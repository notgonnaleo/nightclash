namespace Nightclash.Shared;

/// <summary>
/// Every screen of the mod.
/// </summary>
public static class ScreenLayouts
{
    const uint Panel = 0xB0080C14;
    const uint Heading = 0xFFB9C6EC;

    /// <summary>
    /// The custom match room: two teams side by side and a line about the match under them.
    /// </summary>
    public static readonly ScreenLayout Room = new("99_000_room",
        Boxes:
        [
            new("TeamABox", 740, 200, 500, 400, Panel),
            new("TeamBBox", 1280, 200, 500, 400, Panel),
            new("InfoBox", 740, 640, 1040, 120, Panel),
        ],
        Pictures:
        [
            new("TeamAHero", 1090, 440, 140, 140),
            new("TeamBHero", 1630, 440, 140, 140),
        ],
        Texts:
        [
            new("TeamATitle", 770, 220, 440, 50, 30, Heading),
            new("TeamAPlayers", 770, 290, 440, 290, 26),
            new("TeamBTitle", 1310, 220, 440, 50, 30, Heading),
            new("TeamBPlayers", 1310, 290, 440, 290, 26),
            new("Info", 770, 660, 980, 90, 26, Align: TextAlign.Center),
        ]);

    public static readonly ScreenLayout[] All = [Room];
}
