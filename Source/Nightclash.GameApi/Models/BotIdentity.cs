namespace Nightclash.GameApi.Models;

/// <summary>
/// Who a bot is for the mod. The game gives its bots no name, no Steam id and no session id of their own.
/// </summary>
public class BotIdentity
{
    /// <summary>
    /// Stands in for the Steam id of a player.
    /// </summary>
    public required ulong SteamId { get; init; }

    /// <summary>
    /// Stands in for the session id of a player.
    /// </summary>
    public required ulong SessionId { get; init; }

    public required string Name { get; init; }
}
