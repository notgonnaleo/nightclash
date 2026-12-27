using Nightclash.Editor.Models;
using Nightclash.Editor.Repositories;

namespace Nightclash.Editor.Endpoints;

/// <summary>
/// Open, make and save our screens.
/// </summary>
public static class ScreenEndpoints
{
    public static void MapScreens(this WebApplication app)
    {
        RouteGroupBuilder screens = app.MapGroup("/api/screens").AddEndpointFilter(async (context, next) =>
        {
            try
            {
                return await next(context);
            }
            catch (InvalidDataException error)
            {
                return Results.BadRequest(new Problem { Message = error.Message });
            }
        });

        screens.MapGet("/", (ScreenRepository repository) => repository.GetScreenNames());

        screens.MapGet("/{name}", (string name, ScreenRepository repository) =>
        {
            OpenScreen? screen = repository.GetScreen(name);
            return screen != null ? Results.Ok(screen) : Results.NotFound(new Problem { Message = $"there is no screen \"{name}\"" });
        });

        screens.MapPost("/", (NewScreen screen, ScreenRepository repository) => repository.CreateScreen(screen.Name));

        screens.MapPut("/{name}", (string name, ScreenChange change, ScreenRepository repository) =>
        {
            OpenScreen? saved = repository.UpdateScreen(name, change);
            return saved != null ? Results.Ok(saved) : Results.Conflict(new Problem { Message = "the file changed outside the editor" });
        });
    }
}
