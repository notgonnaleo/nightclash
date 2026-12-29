using NetCord.Gateway;
using NetCord.Hosting.Gateway;
using Nightclash.Bot.Models;
using Nightclash.Bot.Services;

var builder = Host.CreateApplicationBuilder(args);

// Discord:Token, Discord:GuildId, Discord:Channels:* come from user secrets locally (Development loads them by
// itself) and from env vars on the server (Discord__Token, ...).
builder.Services.Configure<DiscordOptions>(builder.Configuration.GetSection("Discord"));

// Guilds is enough to rename channels and, later, to receive slash commands. No privileged intents.
builder.Services.AddDiscordGateway(o => o.Intents = GatewayIntents.Guilds);

var apiBaseUrl = builder.Configuration["Server:NightclashApiUrl"]
    ?? throw new InvalidOperationException("Server:NightclashApiUrl is not set (user secrets locally, env var Server__NightclashApiUrl on the server)");
builder.Services.AddHttpClient<NightclashApiClient>(c => c.BaseAddress = new Uri(apiBaseUrl));

builder.Services.AddHostedService<LivePlayersWorker>();

var host = builder.Build();
host.Run();
