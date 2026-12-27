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
    /// The scoreboard at the end of a match: the whole screen, made of the same textures as the game's own Result.
    /// </summary>
    public static readonly ScreenLayout Scoreboard = GetScoreboard();

    /// <summary>
    /// The scoreboard's rows, and how many gaps between teams can be above one: 6 players make at most 3 teams of more than one.
    /// </summary>
    public const int ScoreboardRows = 6;
    public const int ScoreboardGaps = 2;

    /// <summary>
    /// Developer test of what can move on a screen (console: animation_test): an animation the game plays by itself, one the mod plays, and a
    /// text the mod moves.
    /// </summary>
    public static readonly ScreenLayout AnimationTest = GetAnimationTest();

    public static readonly ScreenLayout[] All = [Room, Scoreboard, AnimationTest];

    /// <summary>
    /// The parts of a row of the scoreboard start with this name. A row is there once for
    /// each number of gaps above it, and the mod shows one of them.
    /// </summary>
    public static string GetScoreboardRow(int row, int gaps)
    {
        return $"Row{row}Gap{gaps}";
    }

    private static ScreenLayout GetAnimationTest()
    {
        const int Left = 740, Width = 1040;
        const int Middle = Left + Width / 2;
        const uint White = 0xFFF4EEDD, Gold = 0xFFE6C874;

        var goesRightAndLeft = new AnimatedText
        {
            Name = "ByItself",
            Text = "BY ITSELF",
            X = Middle,
            Y = 330,
            Width = 500,
            Size = 44,
            Color = White,
            FrameCount = 60,
            PlaysByItself = true,
            Marks =
            [
                new AnimationMark { Frame = 0, MoveX = -240, Opacity = 0.4 },
                new AnimationMark { Frame = 30, MoveX = 240 },
                new AnimationMark { Frame = 59, MoveX = -240, Opacity = 0.4 },
            ],
        };
        var point = new AnimatedText
        {
            Name = "Point",
            Text = "+1 POINT",
            X = Middle,
            Y = 550,
            Width = 900,
            Size = 90,
            Color = Gold,
            FrameCount = 45,
            Marks =
            [
                new AnimationMark { Frame = 0, Scale = 2, Opacity = 0 },
                new AnimationMark { Frame = 7 },
                new AnimationMark { Frame = 32 },
                new AnimationMark { Frame = 44, Scale = 0.8, Opacity = 0 },
            ],
        };

        return new ScreenLayout("99_002_animation_test",
            Boxes:
            [
                new("ByItselfBox", Left, 200, Width, 200),
                new("PointBox", Left, 420, Width, 200),
                new("MovedBox", Left, 640, Width, 200),
            ],
            Pictures: [],
            Texts:
            [
                new("ByItselfTitle", Left + 30, 212, Width - 60, 40, 24, Heading),
                new("PointTitle", Left + 30, 432, Width - 60, 40, 24, Heading),
                new("MovedTitle", Left + 30, 652, Width - 60, 40, 24, Heading),
                new("Moved", Left + 60, 730, 400, 70, 44, White),
            ])
        {
            Animations = [goesRightAndLeft, point],
        };
    }

    private static ScreenLayout GetScoreboard()
    {
        const int StageWidth = 1920, StageHeight = 1080;
        const int Left = 240, Width = 1440; // of the rows
        const int FirstRowY = 246, RowHeight = 86, RowSpacing = 94, TeamGap = 18;
        const int KillsX = 1325, DeathsX = 1495, NumberWidth = 150;
        const int LineX = 40, LineWidth = 1840, LineHeight = 42;
        const uint Light = 0xFFE8E2D0, Dim = 0xFFA9B3C3, Gold = 0xFFE6C874, Red = 0xFFD98A80;

        var blueScreen = new MenuTexture("MENU_Cmn_bg_01", 3840, 2160);
        var titleGlow = new MenuTexture("MENU_In_Title_00", 956, 224);
        var line = new MenuTexture("MENU_In_Line_02", 3680, 192);
        var darkPanel = new MenuTexture("MENU_In_bg_00", 878, 284); // fades out to the right
        var thinEdges = new MenuTexture("MENU_In_bg_08", 1094, 150); // a line above and one below
        var litCorner = new MenuTexture("MENU_FE_LevelMotif_01", 344, 158); // the top left one
        var litFrame = new MenuTexture("MENU_In_Cursor_09", 1332, 332);
        var blueCollar = new MenuTexture("MENU_FE_PlayerCollar_01", 6, 152);
        var redCollar = new MenuTexture("MENU_FE_PlayerCollar_03", 6, 152);

        List<TextureShape> textures =
        [
            new("BlueScreen", 0, 0, StageWidth, StageHeight, blueScreen),
            new("TitleGlow", 0, 10, 740, 112, titleGlow),
            new("TopLine", LineX, 146, LineWidth, LineHeight, line),
            new("BottomLine", LineX, 944, LineWidth, LineHeight, line),
        ];
        List<PictureShape> pictures = [new("TitleIcon", 41, 23, 82, 82)];
        List<TextShape> texts =
        [
            new("Victory", 138, 32, 700, 64, 44, Gold),
            new("Defeat", 138, 32, 700, 64, 44, Red),
            new("Mode", 1260, 26, 600, 42, 28, Light, TextAlign.Right),
            new("MatchTime", 1260, 64, 600, 34, 21, Dim, TextAlign.Right),
            new("KillsTitle", KillsX, 204, NumberWidth, 32, 20, Dim, TextAlign.Center),
            new("DeathsTitle", DeathsX, 204, NumberWidth, 32, 20, Dim, TextAlign.Center),
        ];
        for (int row = 0; row < ScoreboardRows; row++)
        {
            for (int gaps = 0; gaps <= Math.Min(row, ScoreboardGaps); gaps++)
            {
                string name = GetScoreboardRow(row, gaps);
                int y = FirstRowY + row * RowSpacing + gaps * TeamGap;
                textures.Add(new($"{name}Edges", Left, y, Width, RowHeight, thinEdges, Opacity: 0.4));
                textures.Add(new($"{name}Panel", Left, y - 4, Width, RowHeight + 8, darkPanel, Opacity: 0.85));
                textures.Add(new($"{name}Corner", Left, y, 560, RowHeight, litCorner));
                textures.Add(new($"{name}Own", Left - 22, y - 11, Width + 30, RowHeight + 22, litFrame));
                textures.Add(new($"{name}OwnTeam", Left - 14, y - 2, 6, RowHeight + 4, blueCollar));
                textures.Add(new($"{name}Rival", Left - 14, y - 2, 6, RowHeight + 4, redCollar));
                pictures.Add(new($"{name}Hero", Left + 104, y + 2, 82, 82));
                texts.Add(new($"{name}Place", Left + 36, y + 17, 60, 54, 36, row == 0 ? Gold : Dim, TextAlign.Center));
                texts.Add(new($"{name}Name", Left + 212, y + 6, 840, 44, 30, Light));
                texts.Add(new($"{name}HeroName", Left + 212, y + 45, 840, 32, 19, Dim));
                texts.Add(new($"{name}Kills", KillsX, y + 18, NumberWidth, 52, 34, Light, TextAlign.Center));
                texts.Add(new($"{name}Deaths", DeathsX, y + 18, NumberWidth, 52, 34, Light, TextAlign.Center));
            }
        }
        return new ScreenLayout("99_001_scoreboard", Boxes: [], Pictures: [.. pictures], Texts: [.. texts])
        {
            Textures = [.. textures],
            Rows = new RowsPlace((StageWidth - RowsPlace.RowWidth) / 2, 884),
        };
    }
}
