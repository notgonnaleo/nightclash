using System.Text.Json.Serialization;

namespace Nightclash.Shared.Models;

/// <summary>
/// What happened to a player in a fight. Our API stores the number (smallint) and sends the text: never renumber, the database keeps the numbers.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<CombatEventType>))]
public enum CombatEventType : short
{
    /// <summary>Went down after a rival's hit (Battle Royale).</summary>
    [JsonStringEnumMemberName("downed")] Downed = 1,
    /// <summary>Died, or in the Arena went down, after a rival's hit: a kill.</summary>
    [JsonStringEnumMemberName("killed")] Killed = 2,
    /// <summary>Died with no rival's hit behind it: an enemy, a fall, the tide, the Arena's overtime.</summary>
    [JsonStringEnumMemberName("died")] Died = 3,
    /// <summary>Got up from a down, revived by another player.</summary>
    [JsonStringEnumMemberName("revived")] Revived = 4,
}
