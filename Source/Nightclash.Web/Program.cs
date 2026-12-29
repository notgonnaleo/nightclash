using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Nightclash.Web;
using Nightclash.Web.Factories;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

// Everything in this project reaches the player's browser: no secret goes in its settings.
string apiUrl = builder.Configuration["ApiUrl"]
    ?? throw new InvalidOperationException("ApiUrl is not set (wwwroot/appsettings.Development.json locally)");
builder.Services.AddScoped(_ => new ApiClient(apiUrl));
builder.Services.AddScoped<AuthFactory>();
builder.Services.AddScoped<LogFactory>();
builder.Services.AddScoped<MatchFactory>();
builder.Services.AddScoped<PlayerFactory>();
builder.Services.AddScoped<StatsFactory>();

await builder.Build().RunAsync();
