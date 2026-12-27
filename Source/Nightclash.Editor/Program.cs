using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.HostFiltering;
using Microsoft.Extensions.FileProviders;
using Nightclash.Editor.Endpoints;
using Nightclash.Editor.Repositories;
using Nightclash.Gfx.Files;

// The UI editor (UI_EDITOR.md): a page to make our screens and change the game's by dragging their pieces.
// Nightclash.Editor [--no-browser] [--unpacked <unpacked game folder>] = starts it and opens it in the browser; Ctrl+C stops it

const string Address = "http://127.0.0.1:5190"; // this PC only

int unpackedAt = Array.IndexOf(args, "--unpacked");
string unpackedFolder = unpackedAt >= 0 && unpackedAt + 1 < args.Length ? args[unpackedAt + 1] : UnpackedGame.DefaultFolder;
string repoRoot = RepoPaths.FindRoot(AppContext.BaseDirectory);
WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    ContentRootPath = Path.Combine(repoRoot, "Source", "Nightclash.Editor"),
});
builder.WebHost.UseUrls(Address);
builder.Logging.SetMinimumLevel(LogLevel.Warning);
// A page of another site cannot reach us by giving its own name to this address.
builder.Services.Configure<HostFilteringOptions>(options => options.AllowedHosts = ["127.0.0.1", "localhost"]);

var textures = new TextureRepository(Path.Combine(repoRoot, "Build", "ui-gallery"));
builder.Services.AddSingleton(textures);
var gameScreens = new GameScreenRepository(unpackedFolder);
builder.Services.AddSingleton(gameScreens);
builder.Services.AddSingleton(new ScreenRepository(UiFolder.GetPath(repoRoot), textures, gameScreens));
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull; // a game screen has thousands of pieces
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
});

WebApplication app = builder.Build();
app.UseHostFiltering();
app.Use((context, next) =>
{
    context.Response.Headers.CacheControl = "no-cache"; // the page's files change while we work on them
    return next(context);
});
app.UseDefaultFiles();
app.UseStaticFiles();
if (Directory.Exists(textures.GalleryFolder))
{
    app.UseStaticFiles(new StaticFileOptions { FileProvider = new PhysicalFileProvider(textures.GalleryFolder), RequestPath = "/gallery" });
}
app.MapScreens();

app.Start();
Console.WriteLine($"The UI editor is at {Address}. Ctrl+C stops it.");
if (!args.Contains("--no-browser"))
{
    Process.Start(new ProcessStartInfo(Address) { UseShellExecute = true });
}
app.WaitForShutdown();
