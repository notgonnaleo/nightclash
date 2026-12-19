using System.Threading.RateLimiting;

namespace Nightclash.Server;

/// <summary>
/// Rate limits per client IP (CLOUD.md §9). The IP is the player's real one only when forwarded headers
/// trust Traefik (Program.cs); otherwise every player behind the proxy would share one counter.
/// </summary>
public static class RateLimits
{
    /// <summary>60 requests per IP per minute: several players can share one IP.</summary>
    public const string PerIp = "per-ip";

    public static IServiceCollection AddRateLimit(this IServiceCollection services) =>
        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.AddPolicy(PerIp, ctx => RateLimitPartition.GetFixedWindowLimiter(
                ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 60,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }));
        });
}
