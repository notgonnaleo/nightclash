namespace Nightclash.Shared.Models;

/// <summary>
/// The version of the mod the signed-in player has installed (PATCH /v1/auth/me).
/// </summary>
public sealed class ModVersionRequest
{
    /// <summary>
    /// The version, such as "0.5.0-beta.2".
    /// </summary>
    public required string ModVersion { get; init; }
}
