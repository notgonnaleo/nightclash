using System.Text.Json.Serialization;

namespace Nightclash.Shared.Models;

/// <summary>
/// Who a release of the mod is for. Our API stores the number (smallint) and sends the text: never renumber, the database keeps the
/// numbers.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<ReleaseChannel>))]
public enum ReleaseChannel : short
{
    /// <summary>
    /// For everyone.
    /// </summary>
    [JsonStringEnumMemberName("stable")] Stable = 0,

    /// <summary>
    /// The next version, only for players whose profile allows it.
    /// </summary>
    [JsonStringEnumMemberName("beta")] Beta = 1,
}
