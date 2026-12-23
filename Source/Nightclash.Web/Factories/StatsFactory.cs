using Nightclash.Shared.Models;

namespace Nightclash.Web.Factories;

/// <summary>
/// The public counts.
/// </summary>
public sealed class StatsFactory(ApiClient api)
{
    /// <summary>
    /// How many players are online and what they are doing. Null when it could not be loaded.
    /// </summary>
    public Task<StatsResponse?> GetStats()
    {
        return api.Get<StatsResponse>("/v1/stats");
    }
}
