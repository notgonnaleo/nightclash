namespace Nightclash.Api.Enums;

/// <summary>
/// The mode a player is searching, playing or practising against bots (CLOUD.md §9). Stored as smallint in <c>players.mode</c>.
/// Values start at 1 so a missing value (0) is never a valid mode.
/// </summary>
public enum GameMode : short
{
    BattleRoyale = 1,
    Arena = 2,
    FreeForAll = 3,
}

public static class GameModes
{
    /// <summary>Reads the wire text the mod sends (<c>br</c>, <c>arena</c>, <c>ffa</c>).</summary>
    public static bool TryParse(string? text, out GameMode mode)
    {
        switch (text)
        {
            case "br": mode = GameMode.BattleRoyale; return true;
            case "arena": mode = GameMode.Arena; return true;
            case "ffa": mode = GameMode.FreeForAll; return true;
            default: mode = default; return false;
        }
    }

    /// <summary>The wire text of a stored value (<c>br</c>, <c>arena</c>, <c>ffa</c>), null for null or an unknown value.</summary>
    public static string? ToWire(short? value) => (GameMode?)value switch
    {
        GameMode.BattleRoyale => "br",
        GameMode.Arena => "arena",
        GameMode.FreeForAll => "ffa",
        _ => null,
    };
}
