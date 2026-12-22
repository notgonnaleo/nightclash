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
}
