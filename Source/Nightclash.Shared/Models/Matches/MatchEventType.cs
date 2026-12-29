using System.Text.Json.Serialization;

namespace Nightclash.Shared.Models;

/// <summary>
/// What happened in a match. Our API stores the number (smallint) and sends the text: never renumber, the database keeps the numbers.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<MatchEventType>))]
public enum MatchEventType : short
{
    /// <summary>An Arena round ended: who won it (nobody = a draw, played again).</summary>
    [JsonStringEnumMemberName("round_ended")] RoundEnded = 1,
    /// <summary>The match was decided: who won it.</summary>
    [JsonStringEnumMemberName("match_ended")] MatchEnded = 2,
    /// <summary>A player left an Arena match (not seen for a while).</summary>
    [JsonStringEnumMemberName("player_left")] PlayerLeft = 3,
}
