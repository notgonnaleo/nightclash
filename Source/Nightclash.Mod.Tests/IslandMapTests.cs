using System.Numerics;
using Nightclash.GameApi.Models;
using Nightclash.Mod.Services;

namespace Nightclash.Mod.Tests;

/// <summary>
/// Where the island is changes from one expedition to the next, and the mod learns it from the player's position. The service is
/// static, so each test first makes it forget the last expedition. Centre is null while the island's position is not known.
/// </summary>
public class IslandMapTests
{
    [Fact]
    public void FiveReadsThatAgreeGiveTheIslandsPosition()
    {
        IslandMapService.Update(null);

        for (int read = 1; read <= 4; read++)
        {
            IslandMapService.Update(GetPlayer(new Vector3(266, 0, 10)));
        }
        Assert.Null(IslandMapService.Centre);

        IslandMapService.Update(GetPlayer(new Vector3(266, 0, 10)));
        Assert.NotNull(IslandMapService.Centre);
    }

    [Fact]
    public void OldPositionDoesNotMoveTheIsland()
    {
        IslandMapService.Update(null);
        for (int read = 1; read <= 5; read++)
        {
            IslandMapService.Update(GetPlayer(new Vector3(266, 0, 10)));
        }
        Vector2? centre = IslandMapService.Centre;
        Assert.NotNull(centre);

        // While the player flies the game keeps their old place on the map: 150 m below where they really are.
        for (int read = 1; read <= 10; read++)
        {
            IslandMapService.Update(GetPlayer(new Vector3(1290, 150, 10)));
        }

        Assert.Equal(centre, IslandMapService.Centre);
    }

    /// <summary>
    /// A player who is always at the same place on the map (tile m60_43_38), at this position of the expedition.
    /// </summary>
    private static Player GetPlayer(Vector3 position)
    {
        return new Player
        {
            Position = position,
            MapLocation = new MapLocation { TileMapId = 0x3C2B2600, PositionInTile = new Vector3(10, 0, 10) },
        };
    }
}
