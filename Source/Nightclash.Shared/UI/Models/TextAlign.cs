using System.Text.Json.Serialization;

namespace Nightclash.Shared.UI.Models;

/// <summary>
/// The side the lines of a text start from, with the game's own numbers.
/// </summary>
public enum TextAlign : byte
{
    [JsonStringEnumMemberName("left")]
    Left = 0,
    [JsonStringEnumMemberName("right")]
    Right = 1,
    [JsonStringEnumMemberName("center")]
    Center = 2,
}
