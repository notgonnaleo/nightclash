using Nightclash.Mod.Modules;
using Nightclash.Shared.Models;

namespace Nightclash.Mod.Tests;

/// <summary>
/// Which mode is played, from the flags the expedition's card sets. A flag that cannot be read is null.
/// </summary>
public class MatchModeTests
{
    [Theory]
    [InlineData(true, false, false, MatchMode.Arena)]
    [InlineData(false, true, false, MatchMode.BattleRoyale)]
    [InlineData(false, false, true, MatchMode.FreeForAll)]
    [InlineData(false, false, false, MatchMode.None)]
    public void EachCardHasItsMode(bool arena, bool battleRoyale, bool freeForAll, MatchMode mode)
    {
        Assert.Equal(mode, MatchModeModule.GetMode(arena, battleRoyale, freeForAll, last: MatchMode.None));
    }

    [Fact]
    public void ModeStaysWhileTheGameLoads()
    {
        Assert.Equal(MatchMode.BattleRoyale, MatchModeModule.GetMode(arena: null, battleRoyale: null, freeForAll: null, last: MatchMode.BattleRoyale));
    }

    [Theory]
    [InlineData(MatchMode.Arena, true)]
    [InlineData(MatchMode.FreeForAll, true)]
    [InlineData(MatchMode.BattleRoyale, false)]
    [InlineData(MatchMode.None, false)]
    public void ArenaAndFreeForAllArePlayedInTheArena(MatchMode mode, bool isArena)
    {
        Assert.Equal(isArena, mode.IsArena());
    }
}
