using System.Text.Json.Serialization;

namespace Nightclash.Shared.Models;

/// <summary>
/// Which of our cards the current expedition was started from. Our API stores the number (smallint) and sends the text: never
/// renumber, the database keeps the numbers.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<MatchMode>))]
public enum MatchMode : short
{
    /// <summary>
    /// Not one of our cards (or no expedition yet).
    /// </summary>
    [JsonStringEnumMemberName("none")] None = 0,
    [JsonStringEnumMemberName("battle_royale")] BattleRoyale = 1,
    [JsonStringEnumMemberName("arena")] Arena = 2,
    [JsonStringEnumMemberName("free_for_all")] FreeForAll = 3,
}

public static class MatchModes
{
    /// <summary>
    /// Played in the arena, in rounds: the Arena and its Free-for-All.
    /// </summary>
    public static bool IsArena(this MatchMode mode) => mode is MatchMode.Arena or MatchMode.FreeForAll;
}
