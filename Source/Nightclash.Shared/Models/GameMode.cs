using System.Text.Json.Serialization;

namespace Nightclash.Shared.Models;

/// <summary>
/// A mode of ours, as our API stores it (smallint) and sends it (the text). Never renumber: the database keeps the numbers.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<GameMode>))]
public enum GameMode : short
{
    [JsonStringEnumMemberName("battle_royale")] BattleRoyale = 1,
    [JsonStringEnumMemberName("arena")] Arena = 2,
    [JsonStringEnumMemberName("free_for_all")] FreeForAll = 3,
}
