using System.Numerics;
using Nightclash.GameApi.Models;
using Nightclash.Mod.Modules;

namespace Nightclash.Mod.Tests;

public class ArenaSpawnTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void TeammatesSpawnThreeMetersApart(int team)
    {
        List<Vector3> spawns = [.. Enumerable.Range(0, 3).Select(place => ArenaModule.GetTeamSpawn(team, place)).OrderBy(spawn => spawn.X)];

        Assert.Equal(3f, Vector3.Distance(spawns[0], spawns[1]));
        Assert.Equal(3f, Vector3.Distance(spawns[1], spawns[2]));
    }

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void FreeForAllPlayersSpawnApartAndFaceTheCentre(int count)
    {
        List<(Vector3 Position, float Yaw)> spawns = [.. Enumerable.Range(0, count).Select(place => ArenaModule.FreeForAllSpawn(place, count))];

        // The spots are on a circle at equal distances, so their average is its centre.
        Vector3 centre = spawns.Aggregate(Vector3.Zero, (sum, spawn) => sum + spawn.Position) / count;

        Assert.Equal(count, spawns.Select(spawn => spawn.Position).Distinct().Count());
        foreach ((Vector3 position, float yaw) in spawns)
        {
            float radians = yaw * MathF.PI / 180;
            Vector3 looksAt = new Vector3(-MathF.Sin(radians), 0, -MathF.Cos(radians)); // yaw 0 faces -z
            Vector3 toCentre = Vector3.Normalize(centre - position);
            Assert.True(Vector3.Dot(looksAt, toCentre) > 0.999f);
        }
    }

    [Fact]
    public void WithoutTeamsTheHostAndTheGuestSpawnApart()
    {
        Assert.Equal((0, 0), ArenaModule.GetSpawnPlace(own: null, SessionRole.Host));
        Assert.Equal((1, 0), ArenaModule.GetSpawnPlace(own: null, SessionRole.Client));
        Assert.Equal((0, 1), ArenaModule.GetSpawnPlace(own: (0, 1), SessionRole.Client)); // their place in their team
    }

    [Fact]
    public void CameraTakesTheNearestOfTheFourDirections()
    {
        Assert.Equal(ArenaModule.CameraFlagFor(0), ArenaModule.CameraFlagFor(44));
        Assert.Equal(ArenaModule.CameraFlagFor(90), ArenaModule.CameraFlagFor(46));
        Assert.Equal(ArenaModule.CameraFlagFor(0), ArenaModule.CameraFlagFor(330));
        Assert.Equal(4, new[] { 0f, 90f, 180f, 270f }.Select(ArenaModule.CameraFlagFor).Distinct().Count());
    }
}
