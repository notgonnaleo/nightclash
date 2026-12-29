using System.Net;
using System.Text.Json;
using Nightclash.Shared.Models;

namespace Nightclash.Tools.Releases;

/// <summary>
/// The number of the next release, from the releases our server already has.
/// </summary>
public static class NextVersion
{
    /// <summary>
    /// Asks the server for the newest releases of the mod or of the launcher and returns the version that comes next.
    /// </summary>
    public static async Task<string> GetNextVersion(ServerClient server, ProductType productType, ReleaseChannel channel)
    {
        string route = productType == ProductType.Launcher ? "/v1/launcher/releases/newest" : "/v1/releases/newest";
        string json = await server.Send(HttpMethod.Get, route, null, HttpStatusCode.OK);
        JsonSerializerOptions options = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
        List<Release> releases = JsonSerializer.Deserialize<List<Release>>(json, options)!;

        string? stable = releases.FirstOrDefault(release => release.Channel == ReleaseChannel.Stable)?.Version;
        string? beta = releases.FirstOrDefault(release => release.Channel == ReleaseChannel.Beta)?.Version;
        return GetNextVersion(channel, stable, beta);
    }

    /// <summary>
    /// While a version is in beta: the next beta of it, or the version itself as a stable. After that, the next patch.
    /// </summary>
    public static string GetNextVersion(ReleaseChannel channel, string? newestStable, string? newestBeta)
    {
        if (newestStable == null && newestBeta == null)
        {
            throw new InvalidOperationException("the server has no release yet: write the first version by hand, such as 0.5.0-beta.1");
        }

        Version? stable = newestStable != null ? Version.Parse(newestStable) : null;
        if (newestBeta != null)
        {
            string[] parts = newestBeta.Split("-beta.");
            if (stable == null || Version.Parse(parts[0]) > stable)
            {
                return channel == ReleaseChannel.Beta ? $"{parts[0]}-beta.{int.Parse(parts[1]) + 1}" : parts[0];
            }
        }

        string nextPatch = $"{stable!.Major}.{stable.Minor}.{stable.Build + 1}";
        return channel == ReleaseChannel.Beta ? $"{nextPatch}-beta.1" : nextPatch;
    }
}
