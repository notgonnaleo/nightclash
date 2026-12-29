using Nightclash.Editor.Models;
using Nightclash.Editor.Repositories;
using Nightclash.Gfx.Models;

namespace Nightclash.Editor.Endpoints;

/// <summary>
/// Open, make and save our screens and our changes to the game's.
/// </summary>
public static class ScreenEndpoints
{
    public static void MapScreens(this WebApplication app)
    {
        RouteGroupBuilder api = app.MapGroup("/api").AddEndpointFilter(async (context, next) =>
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

        api.MapGet("/game-screens", (GameScreenRepository repository) => repository.GetNames());

        api.MapGet("/game-screens/{name}", (string name, GameScreenRepository repository) =>
        {
            GameScreen? screen = repository.GetScreen(name);
            return screen != null ? Results.Ok(screen) : Results.NotFound(new Problem { Message = $"the unpacked game has no screen \"{name}\"" });
        });

        api.MapGet("/screens", (ScreenRepository repository) => repository.GetScreens());

        api.MapGet("/screens/{name}", (string name, ScreenRepository repository) =>
        {
            OpenScreen? screen = repository.GetScreen(name);
            return screen != null ? Results.Ok(screen) : Results.NotFound(new Problem { Message = $"there is no screen \"{name}\"" });
        });

        api.MapPost("/screens", (NewScreen screen, ScreenRepository repository) => repository.CreateScreen(screen.Name, screen.Content));

        api.MapPut("/screens/{name}", (string name, ScreenChange change, ScreenRepository repository) =>
        {
            OpenScreen? saved = repository.UpdateScreen(name, change);
            return saved != null ? Results.Ok(saved) : Results.Conflict(new Problem { Message = "the file changed outside the editor" });
        });
    }
}
