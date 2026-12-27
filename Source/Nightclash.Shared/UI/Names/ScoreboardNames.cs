// Written by "Nightclash.Tools gamedata". Change the JSON, not this file.
namespace Nightclash.Shared.UI.Names;

/// <summary>
/// The names of the pieces in UI/Screens/scoreboard.json.
/// </summary>
public static class ScoreboardNames
{
    public const string File = "scoreboard";
    public const string BlueScreen = "BlueScreen";
    public const string TitleGlow = "TitleGlow";
    public const string TopLine = "TopLine";
    public const string BottomLine = "BottomLine";
    public const string TitleIcon = "TitleIcon";
    public const string Victory = "Victory";
    public const string Defeat = "Defeat";
    public const string Mode = "Mode";
    public const string MatchTime = "MatchTime";
    public const string KillsTitle = "KillsTitle";
    public const string DeathsTitle = "DeathsTitle";

    public const int RowCount = 6;

    public static string GetRow(int copy)
    {
        return $"Row{copy}";
    }

    public static string GetRowEdges(int copy)
    {
        return $"Row{copy}/Edges";
    }

    public static string GetRowPanel(int copy)
    {
        return $"Row{copy}/Panel";
    }

    public static string GetRowCorner(int copy)
    {
        return $"Row{copy}/Corner";
    }

    public static string GetRowOwn(int copy)
    {
        return $"Row{copy}/Own";
    }

    public static string GetRowOwnTeam(int copy)
    {
        return $"Row{copy}/OwnTeam";
    }

    public static string GetRowRival(int copy)
    {
        return $"Row{copy}/Rival";
    }

    public static string GetRowHero(int copy)
    {
        return $"Row{copy}/Hero";
    }

    public static string GetRowPlace(int copy)
    {
        return $"Row{copy}/Place";
    }

    public static string GetRowName(int copy)
    {
        return $"Row{copy}/Name";
    }

    public static string GetRowHeroName(int copy)
    {
        return $"Row{copy}/HeroName";
    }

    public static string GetRowKills(int copy)
    {
        return $"Row{copy}/Kills";
    }

    public static string GetRowDeaths(int copy)
    {
        return $"Row{copy}/Deaths";
    }
}
