namespace Nightclash.Mod.Models;

/// <summary>
/// One player of a finished match, a row of the scoreboard.
/// </summary>
public class MatchResultPlayer
{
    /// <summary>
    /// The team's place in the list (0 = the first). A player alone is a team.
    /// </summary>
    public required int Team { get; init; }

    /// <summary>
    /// The team's place in the match (1 = the winner), only on the first player of the team. Null in the Arena, which has no places.
    /// </summary>
    public required int? Place { get; init; }

    /// <summary>
    /// The character's name.
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// The Nightfarer they played.
    /// </summary>
    public required Hero Hero { get; init; }

    /// <summary>
    /// This game's player.
    /// </summary>
    public required bool IsLocalPlayer { get; init; }

    /// <summary>
    /// This game's player or a teammate.
    /// </summary>
    public required bool IsOwnTeam { get; init; }

    /// <summary>
    /// They were gone before the match was decided.
    /// </summary>
    public required bool HasLeft { get; init; }

    /// <summary>
    /// Their kills in the match.
    /// </summary>
    public required int Kills { get; init; }

    /// <summary>
    /// Their deaths in the match.
    /// </summary>
    public required int Deaths { get; init; }
}
