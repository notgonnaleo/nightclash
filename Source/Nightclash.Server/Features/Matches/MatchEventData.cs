using System.Text.Json.Serialization;

namespace Nightclash.Server.Features.Matches;

/// <summary>
/// The data column of a match_events row.
/// </summary>
public sealed class MatchEventData
{
    [JsonPropertyName("winners")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<long>? Winners { get; init; }

    [JsonPropertyName("timed")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Timed { get; init; }

    /// <summary>
    /// The bot who left, 1 = "Bot 1". Null for a player.
    /// </summary>
    [JsonPropertyName("bot")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Bot { get; init; }
}
