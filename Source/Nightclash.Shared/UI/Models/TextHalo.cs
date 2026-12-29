namespace Nightclash.Shared.UI.Models;

/// <summary>
/// A black shade around letters, the same on every side.
/// </summary>
public sealed class TextHalo
{
    /// <summary>
    /// How far it goes, in pixels.
    /// </summary>
    public required int Blur { get; init; }

    /// <summary>
    /// How dark it is, from 1.
    /// </summary>
    public required int Strength { get; init; }
}
