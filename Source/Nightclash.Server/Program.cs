using System.Text.Json;
using Dapper;
using Microsoft.AspNetCore.HttpOverrides;
using Nightclash.Server;
using Nightclash.Server.Features.Auth;
using Nightclash.Server.Features.Logs;
using Nightclash.Server.Features.Matches;
using Nightclash.Server.Features.Players;
using Nightclash.Server.Features.Presence;
using Nightclash.Server.Features.Releases;
using Nightclash.Server.Features.Stats;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);

// Database connection string local secret is ConnectionStrings:Postgres
var connectionString = builder.Configuration.GetConnectionString("Postgres")
    ?? throw new InvalidOperationException("ConnectionStrings:Postgres is not set (user secrets locally, env var on the server)");
builder.Services.AddSingleton(NpgsqlDataSource.Create(connectionString));

// The database is snake_case, C# is PascalCase; the JSON on the wire is snake_case too.
DefaultTypeMap.MatchNamesWithUnderscores = true;
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower);

// The site's address, such as https://example.com with no slash at the end: the only page that may call us from a browser.
var siteUrl = builder.Configuration["Web:Url"]
    ?? throw new InvalidOperationException("Web:Url is not set (user secrets locally, env var on the server)");
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.WithOrigins(siteUrl).AllowAnyHeader().AllowAnyMethod().AllowCredentials()));

builder.Services.AddOutputCache();

// Behind Dokploy's Traefik the API sees Traefik's IP. Read the player's IP from X-Forwarded-For, but only when the
// request comes from Traefik's Docker network (ForwardedHeaders:ProxyNetwork, e.g. 10.0.1.0/24, set on the server).
// Unset (local runs): the middleware stays off. It must never run with an empty trust list: ASP.NET then trusts
// every sender, and anyone could fake the header to dodge the rate limit.
var proxyNetwork = builder.Configuration["ForwardedHeaders:ProxyNetwork"];
if (!string.IsNullOrEmpty(proxyNetwork))
{
    builder.Services.Configure<ForwardedHeadersOptions>(o =>
    {
        o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        o.KnownIPNetworks.Clear();
        o.KnownProxies.Clear();
        o.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(proxyNetwork));
    });
}
builder.Services.AddRateLimit();
builder.Services.AddHostedService<LogCleanupService>();
builder.Services.AddHostedService<PlayerNameService>();

var app = builder.Build();

if (!string.IsNullOrEmpty(proxyNetwork))
    app.UseForwardedHeaders();
app.UseCors();
app.UseRateLimiter();
app.UseOutputCache();

app.MapGet("/", () => "Hello World!");
app.MapPresence();
app.MapOnlineList();
app.MapStats();
app.MapMatches();
app.MapMatchList();
app.MapPlayerEvents();
app.MapPlayerList();
app.MapLogs();
app.MapLogList();
app.MapReleases();
app.MapAuth();

app.Run();
