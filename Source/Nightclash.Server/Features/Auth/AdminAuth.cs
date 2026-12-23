using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;

namespace Nightclash.Server.Features.Auth;

/// <summary>
/// The admin's Basic Auth, for our own Nightclash.Tools. PROVISIONAL: one user and password from the settings, until we have our own accounts.
/// </summary>
public static class AdminAuth
{
    /// <summary>
    /// True when the request has the admin's user and password.
    /// </summary>
    public static bool IsAdmin(HttpRequest request, IConfiguration config)
    {
        string user = GetSetting(config, "Admin:User");
        string password = GetSetting(config, "Admin:Password");
        string expected = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{user}:{password}"));

        if (!AuthenticationHeaderValue.TryParse(request.Headers.Authorization, out AuthenticationHeaderValue? sent)
            || !sent.Scheme.Equals("Basic", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }
        // Takes the same time whether the password is close or not, so the answer's time tells nothing.
        return CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(Encoding.UTF8.GetBytes(sent.Parameter ?? "")),
            SHA256.HashData(Encoding.UTF8.GetBytes(expected)));
    }

    private static string GetSetting(IConfiguration config, string name)
    {
        string? value = config[name];
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"{name} is not set (user secrets locally, env var on the server)");
        }
        return value;
    }
}
