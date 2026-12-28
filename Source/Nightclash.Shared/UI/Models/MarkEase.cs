using System.Text.Json.Serialization;

namespace Nightclash.Shared.UI.Models;

/// <summary>
/// How a value goes from one mark to the next.
/// </summary>
public enum MarkEase
{
    /// <summary>
    /// At the same speed all the way.
    /// </summary>
    [JsonStringEnumMemberName("steady")]
    Steady,

    /// <summary>
    /// Slows down at the end.
    /// </summary>
    [JsonStringEnumMemberName("out")]
    Out,

    /// <summary>
    /// Starts slowly.
    /// </summary>
    [JsonStringEnumMemberName("in")]
    In,

    /// <summary>
    /// Stays, then jumps.
    /// </summary>
    [JsonStringEnumMemberName("hold")]
    Hold,
}
