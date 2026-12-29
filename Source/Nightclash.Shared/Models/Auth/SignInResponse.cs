namespace Nightclash.Shared.Models;

/// <summary>
/// Answer to a sign-in that Steam confirmed.
/// </summary>
public sealed class SignInResponse
{
    /// <summary>
    /// The secret that says who the player is from now on, sent as "Authorization: Bearer ...".
    /// </summary>
    public required string Token { get; init; }

    /// <summary>
    /// The player who signed in.
    /// </summary>
    public required PlayerAccount Player { get; init; }
}
