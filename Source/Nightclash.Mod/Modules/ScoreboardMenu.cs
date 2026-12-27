using Nightclash.GameApi.UI;
using Nightclash.Mod.Models;
using Nightclash.Shared;

namespace Nightclash.Mod.Modules;

/// <summary>
/// The scoreboard at the end of a match (SCOREBOARD.md §11): who won, everyone's place, kills and deaths. It takes the place of the
/// game's own Result screen, the map after an expedition. If it could not, it opens once the player is back at the Roundtable. It stays until they
/// press Continue; at the Roundtable it also goes away by itself when their next match is found.
/// </summary>
public static class ScoreboardMenu
{
    private static MatchResult? waiting; // not shown yet
    private static long calmSinceMs; // no window of the game is open since, 0 = one is
    private static Screen? screen;
    private static Screen? resultScreen; // the one for the Result's place, from the decision until the player is back

    public static void Update(GameSnapshot snapshot)
    {
        const long OpenAfterCalmMs = 1000; // the game opens windows of its own right after a loading screen, and ours change places

        MatchResult? result = MatchResultModule.TakeResult();
        if (result != null)
        {
            waiting = result;
        }

        if (snapshot.Local == null || !snapshot.Local.IsPlayerAtRoundtable)
        {
            if (snapshot.Local != null)
            {
                UpdateResultScreen();
            }
            Close();
            calmSinceMs = 0;
            return;
        }
        if (resultScreen != null)
        {
            if (ResultScreenHost.WasShown)
            {
                waiting = null;
            }
            resultScreen = null;
            ResultScreenHost.UpdateResultScreen(null);
        }
        if (MatchmakingModule.InMatch)
        {
            Close();
            waiting = null;
            return;
        }
        if (waiting == null)
        {
            return;
        }

        long now = Environment.TickCount64;
        if (!Menu.CanOpenNow)
        {
            calmSinceMs = 0;
            return;
        }
        if (calmSinceMs == 0)
        {
            calmSinceMs = now;
        }
        if (now - calmSinceMs < OpenAfterCalmMs)
        {
            return;
        }

        screen = GetScreen(waiting);
        screen.Open();
        waiting = null;
        calmSinceMs = 0;
    }

    /// <summary>
    /// Shows this result as soon as no window is open, at the Roundtable only.
    /// </summary>
    public static void Show(MatchResult result)
    {
        waiting = result;
    }

    /// <summary>
    /// The match is decided, or still counts a last kill: the screen that comes instead of the Result.
    /// </summary>
    private static void UpdateResultScreen()
    {
        MatchResult? decided = MatchResultModule.GetDecidedResult();
        if (decided == null)
        {
            return;
        }

        if (resultScreen == null)
        {
            resultScreen = GetScreen(decided);
            ResultScreenHost.UpdateResultScreen(resultScreen);
        }
        else
        {
            UpdateTexts(resultScreen, decided);
        }
    }

    private static Screen GetScreen(MatchResult result)
    {
        var board = new Screen(ScreenLayouts.Scoreboard, result.ModeText) { new Button("Continue") };
        UpdateTexts(board, result);
        return board;
    }

    private static void Close()
    {
        if (screen != null)
        {
            screen.Close();
            screen = null;
        }
    }

    private static void UpdateTexts(Screen board, MatchResult result)
    {
        board.Picture("TitleIcon").Icon = Icon.Result;
        board.Label("Victory").Text = result.IsWon ? GetResultText(result) : "";
        board.Label("Defeat").Text = result.IsWon ? "" : GetResultText(result);
        board.Label("Mode").Text = result.ModeText;
        board.Label("MatchTime").Text = $"Match time {HudTimerModule.GetTimeText(result.Seconds)}";
        board.Label("KillsTitle").Text = "Kills";
        board.Label("DeathsTitle").Text = "Deaths";

        for (int row = 0; row < ScreenLayouts.ScoreboardRows; row++)
        {
            MatchResultPlayer? player = row < result.Players.Count ? result.Players[row] : null;
            for (int gaps = 0; gaps <= Math.Min(row, ScreenLayouts.ScoreboardGaps); gaps++)
            {
                bool isShown = player != null && gaps == GetGaps(result.Players, row);
                UpdateRow(board, ScreenLayouts.GetScoreboardRow(row, gaps), isShown ? player : null);
            }
        }
    }

    /// <summary>
    /// A row with its player, hidden without one.
    /// </summary>
    private static void UpdateRow(Screen board, string row, MatchResultPlayer? player)
    {
        board.Find($"{row}Edges").Visible = player != null;
        board.Find($"{row}Panel").Visible = player != null;
        board.Find($"{row}Corner").Visible = player != null && !player.IsLocalPlayer;
        board.Find($"{row}Own").Visible = player != null && player.IsLocalPlayer;
        board.Find($"{row}OwnTeam").Visible = player != null && player.IsOwnTeam;
        board.Find($"{row}Rival").Visible = player != null && !player.IsOwnTeam;
        if (player == null)
        {
            return; // its picture and texts are empty
        }

        board.Picture($"{row}Hero").Icon = player.Hero != Hero.None ? Icon.HeroPortrait(player.Hero) : null;
        board.Label($"{row}Place").Text = player.Place != null ? player.Place.Value.ToString() : "";
        board.Label($"{row}Name").Text = player.Name;
        board.Label($"{row}HeroName").Text = GetHeroText(player);
        board.Label($"{row}Kills").Text = player.Kills.ToString();
        board.Label($"{row}Deaths").Text = player.Deaths.ToString();
    }

    internal static string GetResultText(MatchResult result)
    {
        string text = result.IsWon ? "Victory" : "Defeat";
        return result.RoundsText != null ? $"{text}   {result.RoundsText}" : text;
    }

    /// <summary>
    /// The line under a player's name: their Nightfarer, and that they left before the end.
    /// </summary>
    internal static string GetHeroText(MatchResultPlayer player)
    {
        string hero = player.Hero != Hero.None ? player.Hero.ToString() : "";
        if (!player.HasLeft)
        {
            return hero;
        }
        return hero != "" ? $"{hero}  ·  left" : "left";
    }

    /// <summary>
    /// The gaps above a row: one before each team after the first. None when everyone played alone.
    /// </summary>
    internal static int GetGaps(IReadOnlyList<MatchResultPlayer> players, int row)
    {
        bool hasTeams = players.GroupBy(player => player.Team).Any(team => team.Count() > 1);
        return hasTeams ? Math.Min(players[row].Team, ScreenLayouts.ScoreboardGaps) : 0;
    }
}
