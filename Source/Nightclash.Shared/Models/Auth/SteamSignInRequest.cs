namespace Nightclash.Shared.Models;

/// <summary>
/// A Steam sign-in, as Steam's page gave it to the launcher (POST /v1/auth/steam).
/// </summary>
public sealed class SteamSignInRequest
{
    /// <summary>
    /// Every "openid." value of Steam's answer, by its full name. The server asks Steam if they are real.
    /// </summary>
    public required Dictionary<string, string> Answer { get; init; }
}
