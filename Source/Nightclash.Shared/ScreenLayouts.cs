namespace Nightclash.Shared;

/// <summary>
/// Every screen of the mod.
/// </summary>
public static class ScreenLayouts
{
    const uint Panel = 0xB0080C14;
    const uint Heading = 0xFFB9C6EC;

    /// <summary>
    /// The ways the custom match room shows its players, in the same place: the mod shows the boxes of one and hides the others.
    /// Each name is a box ("...Box"), its title ("...Title") and its players ("...Players").
    /// </summary>
    public static readonly string[] RoomTwoTeams = ["TeamA", "TeamB"];
    public static readonly string[] RoomThreeTeams = ["ThirdA", "ThirdB", "ThirdC"];
    public static readonly string[] RoomNoTeams = ["Everyone"];

    /// <summary>
    /// The custom match room: who is in it, team by team, and what there is to say about the match under them.
    /// </summary>
    public static readonly ScreenLayout Room = new("99_000_room",
        Boxes:
        [
            new("TeamABox", 740, 200, 500, 400, Panel),
            new("TeamBBox", 1280, 200, 500, 400, Panel),
            new("ThirdABox", 740, 200, 320, 400, Panel),
            new("ThirdBBox", 1100, 200, 320, 400, Panel),
            new("ThirdCBox", 1460, 200, 320, 400, Panel),
            new("EveryoneBox", 740, 200, 1040, 400, Panel),
            new("InfoBox", 740, 640, 1040, 160, Panel),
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
            new("ThirdATitle", 765, 220, 270, 50, 30, Heading),
            new("ThirdAPlayers", 765, 290, 270, 290, 26),
            new("ThirdBTitle", 1125, 220, 270, 50, 30, Heading),
            new("ThirdBPlayers", 1125, 290, 270, 290, 26),
            new("ThirdCTitle", 1485, 220, 270, 50, 30, Heading),
            new("ThirdCPlayers", 1485, 290, 270, 290, 26),
            new("EveryoneTitle", 770, 220, 980, 50, 30, Heading),
            new("EveryonePlayers", 770, 290, 980, 290, 26),
            new("Info", 770, 660, 980, 130, 26, Align: TextAlign.Center),
        ]);

    public static readonly ScreenLayout[] All = [Room];
}
