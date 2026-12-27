namespace Nightclash.Shared;

/// <summary>
/// Every screen of the mod.
/// </summary>
public static class ScreenLayouts
{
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
            new("TeamABox", 740, 200, 500, 400),
            new("TeamBBox", 1280, 200, 500, 400),
            new("ThirdABox", 740, 200, 320, 400),
            new("ThirdBBox", 1100, 200, 320, 400),
            new("ThirdCBox", 1460, 200, 320, 400),
            new("EveryoneBox", 740, 200, 1040, 400),
            new("InfoBox", 740, 640, 1040, 160),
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

    /// <summary>
    /// The scoreboard at the end of a match.
    /// </summary>
    public static readonly ScreenLayout Scoreboard = GetScoreboard();

    /// <summary>
    /// The scoreboard's rows, and how many gaps between teams can be above one: 6 players make at most 3 teams of more than one.
    /// </summary>
    public const int ScoreboardRows = 6;
    public const int ScoreboardGaps = 2;

    public static readonly ScreenLayout[] All = [Room, Scoreboard];

    /// <summary>
    /// The parts of a row of the scoreboard start with this name. A part cannot move while the game runs, so a row is there once for
    /// each number of gaps above it, and the mod shows one of them.
    /// </summary>
    public static string GetScoreboardRow(int row, int gaps)
    {
        return $"Row{row}Gap{gaps}";
    }

    private static ScreenLayout GetScoreboard()
    {
        const int Left = 550, Right = 1370; // of the rows
        const int FirstRowY = 316, RowHeight = 66, RowSpacing = 72, TeamGap = 16;
        const int KillsX = 1110, DeathsX = 1240, NumberWidth = 110;
        const uint Panel = 0xF210151D, RowBack = 0xFF1A212C, OwnRowBack = 0xFF28354A, OwnTeam = 0xFF5B8FD0, Rival = 0xFFA8483F;
        const uint Light = 0xFFE8E2D0, Dim = 0xFFA9B3C3, Gold = 0xFFE6C874, Red = 0xFFD98A80;

        List<BarShape> bars = [new("Panel", 510, 150, 900, 760, Panel)];
        List<PictureShape> emblems = [];
        List<TextShape> texts =
        [
            new("Victory", Left, 176, 480, 72, 48, Gold),
            new("Defeat", Left, 176, 480, 72, 48, Red),
            new("Mode", Right - 400, 180, 400, 40, 26, Light, TextAlign.Right),
            new("MatchTime", Right - 400, 220, 400, 32, 20, Dim, TextAlign.Right),
            new("KillsTitle", KillsX, 280, NumberWidth, 30, 18, Dim, TextAlign.Right),
            new("DeathsTitle", DeathsX, 280, NumberWidth, 30, 18, Dim, TextAlign.Right),
        ];
        for (int row = 0; row < ScoreboardRows; row++)
        {
            for (int gaps = 0; gaps <= Math.Min(row, ScoreboardGaps); gaps++)
            {
                string name = GetScoreboardRow(row, gaps);
                int y = FirstRowY + row * RowSpacing + gaps * TeamGap;
                bars.Add(new($"{name}Back", Left, y, Right - Left, RowHeight, RowBack));
                bars.Add(new($"{name}Own", Left, y, Right - Left, RowHeight, OwnRowBack));
                bars.Add(new($"{name}OwnTeam", Left, y, 6, RowHeight, OwnTeam));
                bars.Add(new($"{name}Rival", Left, y, 6, RowHeight, Rival));
                emblems.Add(new($"{name}Hero", Left + 70, y + 7, 52, 52));
                texts.Add(new($"{name}Place", Left + 14, y + 13, 48, 42, 26, Dim, TextAlign.Center));
                texts.Add(new($"{name}Name", Left + 138, y + 2, 410, 40, 26, Light));
                texts.Add(new($"{name}HeroName", Left + 138, y + 36, 410, 28, 17, Dim));
                texts.Add(new($"{name}Kills", KillsX, y + 11, NumberWidth, 44, 28, Light, TextAlign.Right));
                texts.Add(new($"{name}Deaths", DeathsX, y + 11, NumberWidth, 44, 28, Light, TextAlign.Right));
            }
        }
        return new ScreenLayout("99_001_scoreboard", Boxes: [], Pictures: [.. emblems], Texts: [.. texts])
        {
            Bars = [.. bars],
            Rows = new RowsPlace((Left + Right - RowsPlace.RowWidth) / 2, 830),
        };
    }
}
