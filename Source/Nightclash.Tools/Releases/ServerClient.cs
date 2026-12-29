using System.Net;
using System.Net.Http.Headers;
using System.Text;

namespace Nightclash.Tools.Releases;

/// <summary>
/// Our server, asked as the admin.
/// </summary>
public sealed class ServerClient
{
    private readonly Uri _address;
    private readonly AuthenticationHeaderValue _credentials;

    public ServerClient(string? apiUrl, string? user, string? password)
    {
        _address = GetAddress(apiUrl);
        if (string.IsNullOrWhiteSpace(user) || string.IsNullOrWhiteSpace(password))
        {
            throw new InvalidOperationException("Admin:User and Admin:Password must be set (user secrets)");
        }
        _credentials = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{user}:{password}")));
    }

    /// <summary>
    /// Sends the request and returns the text of the answer. Throws when the server does not answer with the expected status.
    /// `publishKey` is only for the route of a stable of the mod, which asks for it instead of the password.
    /// </summary>
    public async Task<string> Send(HttpMethod method, string route, HttpContent? content, HttpStatusCode expected, string? publishKey = null)
    {
        using HttpRequestMessage request = new(method, new Uri(_address, route)) { Content = content };
        request.Headers.Authorization = _credentials;
        if (publishKey != null)
        {
            request.Headers.Add("X-Publish-Key", publishKey);
        }
        request.Headers.ExpectContinue = content != null; // a zip is only sent after the server takes the password

        // No redirects: the password only goes to the address in the setting.
        using HttpClient http = new(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromMinutes(10) };
        using HttpResponseMessage response = await http.SendAsync(request);
        string text = await response.Content.ReadAsStringAsync();
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            if (publishKey != null)
            {
                throw new InvalidOperationException("wrong publish key: Release:PublishKey must be the server's Release__PublishKey");
            }
            throw new InvalidOperationException("wrong user or password: they must be the server's Admin__User and Admin__Password");
        }
        if (response.StatusCode != expected)
        {
            throw new InvalidOperationException($"the server answered {(int)response.StatusCode}: {text}");
        }
        return text;
    }

    /// <summary>
    /// The server's address, checked: the password never travels without https, except to a server on this PC.
    /// </summary>
    private static Uri GetAddress(string? apiUrl)
    {
        if (string.IsNullOrWhiteSpace(apiUrl))
        {
            throw new InvalidOperationException("Server:NightclashApiUrl is not set (user secrets)");
        }
        if (!Uri.TryCreate(apiUrl, UriKind.Absolute, out Uri? address) || (address.Scheme != Uri.UriSchemeHttps && !address.IsLoopback))
        {
            throw new InvalidOperationException("Server:NightclashApiUrl must be an https address");
        }
        return address;
    }
}
