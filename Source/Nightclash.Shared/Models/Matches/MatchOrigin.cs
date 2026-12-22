using System.Text.Json.Serialization;

namespace Nightclash.Shared.Models;

/// <summary>
/// How a match was started. Our API stores the number (smallint) and sends the text: never renumber, the database keeps the numbers.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<MatchOrigin>))]
public enum MatchOrigin : short
{
    /// <summary>Commence on one of our cards: the matchmaking queue found the players.</summary>
    [JsonStringEnumMemberName("queue")] Queue = 1,
    /// <summary>The start button of a custom match room.</summary>
    [JsonStringEnumMemberName("room")] Room = 2,
}
