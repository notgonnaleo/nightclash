using System.Globalization;
using System.Text.RegularExpressions;

namespace Nightclash.Server.Services;

/// <summary>
/// Checks a Steam sign-in (OpenID 2.0, CLOUD.md §6): the values come from the player's PC or browser, so nothing in them counts until Steam
/// itself says it wrote them.
/// </summary>
public static class SteamSignInService
{
    private const string SteamOpenIdUrl = "https://steamcommunity.com/openid/login";

    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(10) };

    /// <summary>
    /// The SteamID64 that signed in, or null when the answer is not a fresh one Steam gave to our launcher, or to our site. Throws
    /// HttpRequestException or OperationCanceledException when Steam cannot be asked.
    /// </summary>
    public static async Task<long?> GetSteamId(Dictionary<string, string> answer, string siteUrl, CancellationToken ct)
    {
        long? steamId = GetClaimedSteamId(answer, siteUrl);
        if (steamId == null)
        {
            return null;
        }

        Dictionary<string, string> question = new(answer) { ["openid.mode"] = "check_authentication" };
        using FormUrlEncodedContent content = new(question);
        using HttpResponseMessage response = await Client.PostAsync(SteamOpenIdUrl, content, ct);
        response.EnsureSuccessStatusCode();
        string text = await response.Content.ReadAsStringAsync(ct);
        bool isValid = text.Split('\n').Any(line => line.Trim() == "is_valid:true");
        return isValid ? steamId : null;
    }

    /// <summary>
    /// True when Steam's answer was made for the sign-in page of our site.
    /// </summary>
    public static bool IsFromSite(Dictionary<string, string> answer, string siteUrl)
    {
        return GetField(answer, "return_to") == siteUrl + "/sign-in";
    }

    /// <summary>
    /// The SteamID64 the answer claims, or null when it was not made for us, is old, or leaves something unsigned.
    /// </summary>
    private static long? GetClaimedSteamId(Dictionary<string, string> answer, string siteUrl)
    {
        const int LongestAnswer = 20;
        string[] signedFields = ["op_endpoint", "claimed_id", "identity", "return_to", "response_nonce"];

        if (answer.Count > LongestAnswer || answer.Keys.Any(key => !key.StartsWith("openid.", StringComparison.Ordinal)))
        {
            return null;
        }
        if (GetField(answer, "mode") != "id_res" || GetField(answer, "op_endpoint") != SteamOpenIdUrl)
        {
            return null;
        }
        string[] signed = GetField(answer, "signed").Split(',');
        if (!signedFields.All(signed.Contains))
        {
            return null;
        }
        bool isOurs = IsFromSite(answer, siteUrl) || IsOurLauncher(GetField(answer, "return_to"));
        if (!isOurs || !IsFresh(GetField(answer, "response_nonce")))
        {
            return null;
        }

        string claimedId = GetField(answer, "claimed_id");
        Match match = Regex.Match(claimedId, @"^https://steamcommunity\.com/openid/id/(7656[0-9]{13})\z");
        if (!match.Success || GetField(answer, "identity") != claimedId)
        {
            return null;
        }
        return long.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// The player's own PC, where only the launcher listens. A sign-in made for any other site stops here: that site could
    /// otherwise use it to sign in to us as that player.
    /// </summary>
    private static bool IsOurLauncher(string returnTo)
    {
        return Uri.TryCreate(returnTo, UriKind.Absolute, out Uri? address)
            && address.Scheme == Uri.UriSchemeHttp
            && address.Host == "localhost"
            && address.UserInfo == ""
            && address.AbsolutePath == "/nightclash-sign-in";
    }

    /// <summary>
    /// The nonce starts with the time Steam wrote it, such as 2026-12-21T20:15:00Z.
    /// </summary>
    private static bool IsFresh(string nonce)
    {
        const int TimeLength = 20;
        TimeSpan longestAge = TimeSpan.FromMinutes(5);

        if (nonce.Length <= TimeLength || !DateTimeOffset.TryParseExact(nonce[..TimeLength], "yyyy-MM-dd'T'HH:mm:ss'Z'",
            CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset writtenAt))
        {
            return false;
        }
        return (DateTimeOffset.UtcNow - writtenAt).Duration() <= longestAge;
    }

    private static string GetField(Dictionary<string, string> answer, string name)
    {
        return answer.GetValueOrDefault("openid." + name) ?? "";
    }
}
