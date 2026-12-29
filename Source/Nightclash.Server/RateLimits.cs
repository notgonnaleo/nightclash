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

    /// <summary>30 log uploads per IP per hour (CLOUD.md §3.3): generous, the size cap per upload is the real protection.</summary>
    public const string LogUpload = "log-upload";

    /// <summary>10 admin requests per IP per 15 minutes: nobody gets to guess the password.</summary>
    public const string BetaUpload = "beta-upload";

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
            o.AddPolicy(LogUpload, ctx => RateLimitPartition.GetFixedWindowLimiter(
                ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 30,
                    Window = TimeSpan.FromHours(1),
                    QueueLimit = 0,
                }));
            o.AddPolicy(BetaUpload, ctx => RateLimitPartition.GetFixedWindowLimiter(
                ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 10,
                    Window = TimeSpan.FromMinutes(15),
                    QueueLimit = 0,
                }));
        });
}
