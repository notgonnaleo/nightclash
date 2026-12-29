using System.Text.Json.Serialization;

namespace Nightclash.Shared.Models;

/// <summary>
/// What a release is of. Our API stores the number (smallint) and sends the text: never renumber, the database keeps the numbers.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<ProductType>))]
public enum ProductType : short
{
    /// <summary>
    /// The mod, Nightclash.zip.
    /// </summary>
    [JsonStringEnumMemberName("mod")] Mod = 0,

    /// <summary>
    /// The players' launcher.
    /// </summary>
    [JsonStringEnumMemberName("launcher")] Launcher = 1,
}
