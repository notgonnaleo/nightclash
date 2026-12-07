namespace Nightclash.Api.Enums;

/// <summary>
/// What a player's game is doing at a heartbeat (CLOUD.md §9). Stored as smallint in <c>players.state</c>.
/// Values start at 1 so a missing value (0) is never a valid state.
/// </summary>
public enum PresenceState : short
{
    Menu = 1,      // the game's menus or the Roundtable
    Searching = 2, // matchmaking
    InMatch = 3,   // an online match
    Bots = 4,      // an offline match against bots
}

public static class PresenceStates
{
    /// <summary>Reads the wire text the mod sends (<c>menu</c>, <c>searching</c>, <c>in_match</c>, <c>bots</c>).</summary>
    public static bool TryParse(string? text, out PresenceState state)
    {
        switch (text)
        {
            case "menu": state = PresenceState.Menu; return true;
            case "searching": state = PresenceState.Searching; return true;
            case "in_match": state = PresenceState.InMatch; return true;
            case "bots": state = PresenceState.Bots; return true;
            default: state = default; return false;
        }
    }

    /// <summary>The wire text of a stored value, null for null or an unknown value.</summary>
    public static string? ToWire(short? value) => (PresenceState?)value switch
    {
        PresenceState.Menu => "menu",
        PresenceState.Searching => "searching",
        PresenceState.InMatch => "in_match",
        PresenceState.Bots => "bots",
        _ => null,
    };
}
