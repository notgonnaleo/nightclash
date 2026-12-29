using System.Text.Json.Serialization;
using Nightclash.Shared.Models;

namespace Nightclash.Server.Features.Players;

/// <summary>
/// The data column of a character_events row: the fields its type sets.
/// </summary>
public sealed class PlayerEventData
{
    [JsonPropertyName("mode")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public MatchMode? Mode { get; init; }

    [JsonPropertyName("team_size")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? TeamSize { get; init; }

    [JsonPropertyName("party_size")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? PartySize { get; init; }

    [JsonPropertyName("public")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Public { get; init; }

    [JsonPropertyName("wait_s")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? WaitSeconds { get; init; }

    [JsonPropertyName("slot")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Slot { get; init; }
}
