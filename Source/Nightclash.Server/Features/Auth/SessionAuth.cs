using Nightclash.Shared.Models;

namespace Nightclash.Server.Features.Auth;

/// <summary>
/// Who may use the routes of the site's admin pages: a player signed in with Steam who is an admin.
/// </summary>
public static class SessionAuth
{
    /// <summary>
    /// The answer for someone who is not an admin, or null for an admin.
    /// </summary>
    public static IResult? GetAdminRefusal(PlayerAccount? account)
    {
        if (account == null)
        {
            return Results.Unauthorized();
        }
        return account.IsAdmin ? null : Results.StatusCode(StatusCodes.Status403Forbidden);
    }
}
