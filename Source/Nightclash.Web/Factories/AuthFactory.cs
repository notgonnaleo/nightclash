using Nightclash.Shared.Models;

namespace Nightclash.Web.Factories;

/// <summary>
/// Signing in with Steam, and who is signed in.
/// </summary>
public sealed class AuthFactory(ApiClient api)
{
    /// <summary>
    /// The signed-in player, or null.
    /// </summary>
    public Task<PlayerAccount?> GetPlayer()
    {
        return api.Get<PlayerAccount>("/v1/auth/me");
    }

    /// <summary>
    /// Signs in with the values Steam sent back to our page. Null when the API did not accept them.
    /// </summary>
    public Task<PlayerAccount?> SignIn(Dictionary<string, string> answer)
    {
        return api.Post<PlayerAccount>("/v1/auth/steam", new SteamSignInRequest { Answer = answer });
    }

    public Task<bool> SignOut()
    {
        return api.Delete("/v1/auth/me");
    }

    /// <summary>
    /// Steam's own sign-in page, which comes back to our /sign-in.
    /// </summary>
    public string GetSteamPageUrl(string siteUrl)
    {
        const string SteamPage = "https://steamcommunity.com/openid/login";
        const string OpenIdVersion = "http://specs.openid.net/auth/2.0";
        const string AnyAccount = "http://specs.openid.net/auth/2.0/identifier_select";

        return SteamPage
            + "?openid.ns=" + Uri.EscapeDataString(OpenIdVersion)
            + "&openid.mode=checkid_setup"
            + "&openid.identity=" + Uri.EscapeDataString(AnyAccount)
            + "&openid.claimed_id=" + Uri.EscapeDataString(AnyAccount)
            + "&openid.realm=" + Uri.EscapeDataString(siteUrl)
            + "&openid.return_to=" + Uri.EscapeDataString(siteUrl + "sign-in");
    }
}
