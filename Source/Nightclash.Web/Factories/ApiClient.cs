using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Components.WebAssembly.Http;

namespace Nightclash.Web.Factories;

/// <summary>
/// Calls our API for the factories. The browser sends the sign-in cookie with every call.
/// </summary>
public sealed class ApiClient(string apiUrl)
{
    // The JSON of our API is snake_case.
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    private readonly HttpClient http = new() { BaseAddress = new Uri(apiUrl) };

    /// <summary>
    /// The answer, or null when the API refused or did not answer.
    /// </summary>
    public Task<T?> Get<T>(string path) where T : class
    {
        return Send<T>(new HttpRequestMessage(HttpMethod.Get, path));
    }

    /// <summary>
    /// The answer, or null when the API refused or did not answer.
    /// </summary>
    public Task<T?> Post<T>(string path, object body) where T : class
    {
        return Send<T>(new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body, options: JsonOptions) });
    }

    /// <summary>
    /// True when the API did it.
    /// </summary>
    public async Task<bool> Delete(string path)
    {
        using HttpResponseMessage? response = await GetResponse(new HttpRequestMessage(HttpMethod.Delete, path));
        return response != null && response.IsSuccessStatusCode;
    }

    private async Task<T?> Send<T>(HttpRequestMessage request) where T : class
    {
        using HttpResponseMessage? response = await GetResponse(request);
        if (response == null || !response.IsSuccessStatusCode)
        {
            return null;
        }
        return await response.Content.ReadFromJsonAsync<T>(JsonOptions);
    }

    private async Task<HttpResponseMessage?> GetResponse(HttpRequestMessage request)
    {
        request.SetBrowserRequestCredentials(BrowserRequestCredentials.Include);
        try
        {
            return await http.SendAsync(request);
        }
        catch (HttpRequestException)
        {
            return null;
        }
    }
}
