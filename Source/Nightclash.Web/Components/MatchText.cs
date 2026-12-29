using Nightclash.Shared.Models;

namespace Nightclash.Web.Components;

/// <summary>
/// How the admin pages write a mode and a team size.
/// </summary>
public static class MatchText
{
    public static string GetMode(MatchMode? mode)
    {
        return mode switch
        {
            MatchMode.BattleRoyale => "Battle Royale",
            MatchMode.Arena => "Arena",
            MatchMode.FreeForAll => "Free-for-All",
            _ => "Not known",
        };
    }

    public static string GetTeamSize(int? teamSize)
    {
        return teamSize switch
        {
            1 => "Solo",
            2 => "Duo",
            3 => "Trio",
            null => "Not known",
            _ => $"Teams of {teamSize}",
        };
    }

    public static string GetOrigin(MatchOrigin origin)
    {
        return origin == MatchOrigin.Room ? "Custom room" : "Queue";
    }

    /// <summary>
    /// How long the match took, in minutes and seconds.
    /// </summary>
    public static string GetDuration(MatchListItem match)
    {
        TimeSpan duration = match.EndedAt - match.StartedAt;
        return $"{(int)duration.TotalMinutes}:{duration.Seconds:00}";
    }

    public static string GetWinners(MatchListItem match)
    {
        if (match.WinnerNames == null)
        {
            return "Not known";
        }
        return match.WinnerNames.Count == 0 ? "Nobody" : string.Join(", ", match.WinnerNames);
    }
}
