namespace Nightclash.Editor.Models;

/// <summary>
/// Why the server did not do what the page asked.
/// </summary>
public sealed class Problem
{
    /// <summary>
    /// What the page shows.
    /// </summary>
    public required string Message { get; init; }
}
